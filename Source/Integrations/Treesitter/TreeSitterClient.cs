using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ZLinq;
using System.Text.RegularExpressions;
using ZLinq.Linq;
namespace Sekani.Integrations.TreeSitter;

public class TreeSitterClient : IDisposable
{
	public bool Active { get; private set; } = false;
	private TSParser _tsParser = new();
	private TSTree? _tsTree;
	private TSQuery? _tsHighlightQuery;
	public event Action<int, int>? SyntaxChanged;
	private TreeSitterAssets? _assets;
	private int _readLength = 0;
	private int _defaultPriority = 100;

	private readonly TSReadCallback _tsInputRead;
	private readonly Func<int, int, Span<char>, int> _getBufferSlice;
	private char[] _tsReadBuffer = Array.Empty<char>();
	private nint _tsReadPtr;
	private bool _needsReparse;

	public TreeSitterClient(Func<int, int, Span<char>, int> getBufferSlice, SyntaxData? syntaxData)
	{
		_tsInputRead = TsInputRead;
		_getBufferSlice = getBufferSlice;
		if (syntaxData is null) return;

		_readLength = 8192;
		_assets = TreeSitterLanguageRegistry.TryGetAssets(syntaxData);
		if (_assets is null || _assets.Language.Ptr == nint.Zero) return;
		_tsParser.set_language(_assets.Language);
		_tsHighlightQuery = _assets.HighlightQuery;
		EnsureReadBuffer(_readLength);
		Active = true;
	}

	public void ParseBuffer(string buf)
	{
		if (!Active) return;
		_tsTree = _tsParser.parse_string(null, buf);
	}

	public void ApplyEdit(TSInputEdit edit)
	{
		if (Active == false || _tsTree is null || _tsHighlightQuery is null) return;
		_tsTree.edit(edit);
		_needsReparse = true;
	}

	public void MaybeReparse()
	{
		if (Active == false || _tsTree is null || _tsHighlightQuery is null) return;
		if (_needsReparse == false) return;
		_needsReparse = false;
		TSInput input = new()
		{
			Payload = nint.Zero,
			Encoding = TSInputEncoding.TSInputEncodingUTF16,
			Read = _tsInputRead
		};

		var newtree = _tsParser.parse(_tsTree, input);
		if (newtree is not null)
		{

			var changed = _tsTree.changed_ranges(newtree);
			_tsTree.Dispose();
			_tsTree = newtree;

			foreach (var range in changed)
				SyntaxChanged?.Invoke((int)range.start_point.row, (int)range.end_point.row);
		}
	}

	private unsafe void EnsureReadBuffer(int chars)
	{
		_tsReadBuffer = GC.AllocateArray<char>(chars, pinned: true);
		_tsReadPtr = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_tsReadBuffer));
	}
	private nint TsInputRead(nint payload, uint byte_index, TSPoint pos, out uint readBytes)
	{
		var index = byte_index / sizeof(ushort);
		var charsRead = _getBufferSlice((int)index, _readLength, _tsReadBuffer.AsSpan());
		var bytesRead = charsRead * sizeof(ushort);
		readBytes = (uint)bytesRead;
		return bytesRead == 0 ? nint.Zero : _tsReadPtr;
	}

	public List<TreeSitterHighlightSpan> GetHighlights(int start, int end)
	{
		if (Active == false || _tsTree == null || _tsHighlightQuery is null) throw new InvalidOperationException();
		MaybeReparse();
		using var cursor = new TSQueryCursor();
		var root = _tsTree!.root_node();
		cursor.set_range((uint)start, (uint)end);
		cursor.exec(_tsHighlightQuery, root);
		List<TreeSitterHighlightSpan> spans = new();
		unsafe
		{
			while (cursor.next_capture(out TSQueryMatch match, out uint index))
			{
				//handle predicates
				if (!SatisifiesPredicate(match))
				{
					cursor.remove_match(match.id);
					continue;
				}
				var caps = (TSQueryCapture*)match.captures;
				var capture = caps[index];
				var node = capture.node;
				int node_start = (int)node.start_offset();
				int node_end = (int)node.end_offset();
				var name = _tsHighlightQuery.capture_name_for_id(capture.index, out uint _);
				spans.Add(new(name, node_start, node_end));
			}
		}
		return spans;
	}

	private unsafe bool PredicateSatisfied(TextPredicate predicate, TSQueryCapture* matchedNodes, int matchedNodesCount)
	{
		var nodes = new ReadOnlySpan<TSQueryCapture>(matchedNodes, matchedNodesCount).AsValueEnumerable().Where(p => p.index == predicate.CaptureId);
		switch (predicate.PredicateKind)
		{
			case EqualString eqs:
				return SatisfiedHelper(predicate, nodes.Select(p =>
				{
					var buffer_offset = p.node.start_offset();
					var end_offset = p.node.end_offset();
					var length = end_offset - buffer_offset;
					//TODO: Do something about this allocation
					var buf = new char[length];
					var written = _getBufferSlice((int)buffer_offset, (int)length, buf.AsSpan());
					var slice = buf.AsSpan().Slice(0, written);
					if (slice.SequenceEqual(_tsHighlightQuery!.string_value_for_id(eqs.value, out _))) return true;
					return false;
				}));
			case MatchString mts:
				return SatisfiedHelper(predicate, nodes.Select(p =>
				{
					var buffer_offset = p.node.start_offset();
					var end_offset = p.node.end_offset();
					var length = end_offset - buffer_offset;
					var buf = new char[length];
					var written = _getBufferSlice((int)buffer_offset, (int)length, buf.AsSpan());
					var slice = buf.AsSpan().Slice(0, written);
					var ismatch = mts.value.IsMatch(slice);
					return ismatch;
				}));
			case AnyString any:
				return SatisfiedHelper(predicate, nodes.Select(p =>
				{
					var buffer_offset = p.node.start_offset();
					var end_offset = p.node.end_offset();
					var length = end_offset - buffer_offset;
					//TODO: Do something about this allocation
					var buf = new char[length];
					var written = _getBufferSlice((int)buffer_offset, (int)length, buf.AsSpan());
					var slice = buf.AsSpan().Slice(0, written);
					return any.value.GetAlternateLookup<ReadOnlySpan<char>>().Contains(slice);
				}));
		}
		return true;
	}

	private bool SatisfiedHelper(TextPredicate predicate, ValueEnumerable<WhereSelect<FromSpan<TSQueryCapture>, TSQueryCapture, bool>, bool> nodes)
	{
		if (predicate.MatchAll)
			return nodes.All(p => p != predicate.Negated);
		else
			return nodes.Any(p => p != predicate.Negated);
	}

	private unsafe bool SatisifiesPredicate(TSQueryMatch match)
	{
		var matchedNodes = (TSQueryCapture*)match.captures;
		var predicates = _assets!.Predicates.ForPattern(match.pattern_index);
		return predicates.AsValueEnumerable().All(p => PredicateSatisfied(p, matchedNodes, match.capture_count));
	}


	public void Dispose()
	{
		Active = false;
		_tsTree?.Dispose();
		_tsTree = null;
		_tsHighlightQuery = null;
		_assets = null;
		_tsParser.Dispose();
	}
}

public readonly record struct TreeSitterHighlightSpan(string Capture, int Start, int End);

internal readonly record struct TextPredicate(uint CaptureId, ITextPredicateKind PredicateKind, bool Negated, bool MatchAll);

internal interface ITextPredicateKind;
internal record struct EqualString(uint value) : ITextPredicateKind;
internal record struct EqualCapture(uint value) : ITextPredicateKind;
internal record struct MatchString(Regex value) : ITextPredicateKind;
internal record struct AnyString(HashSet<string> value) : ITextPredicateKind;


