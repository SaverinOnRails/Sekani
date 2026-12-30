using System.Buffers;
using System.Globalization;
using System.Text;

namespace Sekani.EditorCore;

internal readonly record struct TextContext(PieceTable Buffer, LineCache Lines);

internal static class Movement
{
	public static int Advance(TextContext ctx, int offset, int count)
	{
		while (count > 0)
		{
			offset = NextGraphemeBoundary(ctx, offset);
			count--;
		}

		while (count < 0)
		{
			offset = PrevGraphemeBoundary(ctx, offset);
			count++;
		}
		return offset;
	}

	public static int NextGraphemeBoundary(TextContext ctx, int offset)
	{
		var pos = ctx.Buffer.GetCoordinate(offset);
		var nextCol = ctx.Lines.GetOrCreate(pos.Line)!.NextCol(pos.Col);
		return nextCol is null ? offset + 1 : ctx.Buffer.GetOffset(new Coordinate(nextCol.Value, pos.Line));
	}

	public static int PrevGraphemeBoundary(TextContext ctx, int offset)
	{
		var pos = ctx.Buffer.GetCoordinate(offset);
		var prevCol = ctx.Lines.GetOrCreate(pos.Line)!.PrevCol(pos.Col);
		return prevCol is null ? offset - 1 : ctx.Buffer.GetOffset(new Coordinate(prevCol.Value, pos.Line));
	}

	public static Range Horizontal(TextContext ctx, Range range, int count, bool extend)
	{
		int direction = Math.Sign(count);
		for (int step = 0; step < Math.Abs(count); step++)
		{
			if (direction > 0 ? range.Head >= ctx.Buffer.BufferLength : range.Head <= 0)
				break;
			range = MoveTo(ctx, range, Advance(ctx, range.Head, direction), extend);
		}
		return range;
	}

	public static Range Vertical(TextContext ctx, Range range, CaretVerticalDirection direction, int count, bool extend)
	{
		int column = range.PreferredVisualColumn ?? VisualColumn(ctx, range);
		for (int step = 0; step < count; step++)
		{
			if (VerticalOffset(ctx, range, direction, column) is not { } offset) break;
			range = MoveTo(ctx, range, offset, extend, trailVisualLine: column == 0);
		}
		return range.WithPreferredVisualColumn(column);
	}

	private static int VisualColumn(TextContext ctx, Range range)
	{
		var pos = ctx.Buffer.GetCoordinate(range.Head);
		pos.TrailVisualLine = range.TrailVisualLine;
		return ctx.Lines.GetOrCreate(pos.Line)?.GetVisualCoordinate(pos).VisualCol ?? 0;
	}

	public static Range Word(TextContext ctx, Range range, WordSelectMotion motion, int count, bool extend)
	{
		for (int step = 0; step < count; step++)
		{
			int? anchor;
			var next = motion.motionKind switch
			{
				MotionKind.NextWordStart => FindNextWordStart(ctx, range.Head, out anchor, motion.motionSubKind),
				MotionKind.CurrentWordStart => FindCurrentWordStart(ctx, range.Head, out anchor, motion.motionSubKind),
				MotionKind.NextWordEnd => FindNextWordEnd(ctx, range.Head, out anchor, motion.motionSubKind),
				_ => throw new ArgumentOutOfRangeException(nameof(motion))
			};
			if (next is null || anchor is null) break;
			range = extend ? MoveTo(ctx, range, next.Value, extend) : new(anchor.Value, next.Value);
		}
		return range;
	}

	public static Range LineStart(TextContext ctx, Range range, bool extend)
	{
		var line = ctx.Buffer.GetCoordinate(range.Head).Line;
		var text = ctx.Buffer.PrintCleanLine(line);
		int firstNonWhiteSpace = 0;
		while (firstNonWhiteSpace < text.Length && char.IsWhiteSpace(text[firstNonWhiteSpace]))
			firstNonWhiteSpace++;
		//Move to first character if no non-whitespace exists
		if (firstNonWhiteSpace == text.Length) firstNonWhiteSpace = 0;
		return MoveTo(ctx, range, ctx.Buffer.GetOffset(new Coordinate(firstNonWhiteSpace, line)), extend);
	}

	public static Range LineEnd(TextContext ctx, Range range, bool extend)
	{
		var line = ctx.Buffer.GetCoordinate(range.Head).Line;
		if (ctx.Lines.GetOrCreate(line) is not { } layout) return range;
		return MoveTo(ctx, range, ctx.Buffer.GetOffset(new Coordinate(layout.LastGraphemeOffset(), line)), extend);
	}

	public static Range SelectLine(TextContext ctx, Range range, int count)
	{
		for (int step = 0; step < count; step++)
		{
			var line = ctx.Buffer.GetCoordinate(range.Head).Line;
			var lineStart = ctx.Buffer.GetOffset(new(0, line));
			var lineEnd = ctx.Buffer.GetOffset(new(ctx.Lines.GetOrCreate(line)!.GraphemeBoundaries.LastOrDefault(), line));

			if (range.From > lineStart)
			{
				range = new(lineStart, lineEnd);
			}
			else if (range.Head != lineEnd)
			{
				range = MoveTo(ctx, range, lineEnd, extend: true);
			}
			else
			{
				var nextLine = line + 1;
				if (ctx.Lines.GetOrCreate(nextLine) is not { } layout) break;
				range = MoveTo(ctx, range, ctx.Buffer.GetOffset(new(layout.GraphemeBoundaries.LastOrDefault(), nextLine)), extend: true);
			}
		}
		return range;
	}

	public static SelectionSet DuplicateRanges(TextContext ctx, SelectionSet selections, int count, CaretVerticalDirection direction)
	{
		List<Range> ranges = [];
		int primaryIndex = selections.PrimaryIndex;

		for (int i = 0; i < selections.Count; i++)
		{
			var range = selections[i];
			bool isPrimary = i == selections.PrimaryIndex;

			if (isPrimary)
			{
				primaryIndex = ranges.Count;
			}
			ranges.Add(range);

			var headCoord = ctx.Buffer.GetCoordinate(range.Head);
			var anchorCoord = ctx.Buffer.GetCoordinate(range.Anchor);

			int minLine = Math.Min(headCoord.Line, anchorCoord.Line);
			int maxLine = Math.Max(headCoord.Line, anchorCoord.Line);
			int height = maxLine - minLine + 1;

			int sels = 0;
			int step = 1;

			while (sels < count)
			{
				int lineDelta = step * height;

				int targetAnchorLine = direction == CaretVerticalDirection.Down
					? anchorCoord.Line + lineDelta
					: anchorCoord.Line - lineDelta;

				int targetHeadLine = direction == CaretVerticalDirection.Down
					? headCoord.Line + lineDelta
					: headCoord.Line - lineDelta;

				if (targetAnchorLine < 0 || targetHeadLine < 0 ||
					targetAnchorLine >= ctx.Buffer.LineFeedCount || targetHeadLine >= ctx.Buffer.LineFeedCount)
				{
					break;
				}

				if (!range.HasActiveSelection)
				{
					if (CanAlign(ctx, headCoord, new(0, targetHeadLine), out int alignedHeadCol))
					{
						var newPos = new Coordinate(alignedHeadCol, targetHeadLine);
						if (isPrimary)
						{
							primaryIndex = ranges.Count;
						}
						ranges.Add(new Range(ctx.Buffer.GetOffset(newPos), range.TrailVisualLine));
						sels++;
					}
				}
				else
				{
					if (CanAlign(ctx, anchorCoord, new(0, targetAnchorLine), out int alignedAnchorCol) &&
						CanAlign(ctx, headCoord, new(0, targetHeadLine), out int alignedHeadCol))
					{
						var newAnchor = new Coordinate(alignedAnchorCol, targetAnchorLine);
						var newHead = new Coordinate(alignedHeadCol, targetHeadLine);

						if (isPrimary)
						{
							primaryIndex = ranges.Count;
						}
						ranges.Add(new Range(ctx.Buffer.GetOffset(newAnchor), ctx.Buffer.GetOffset(newHead), range.TrailVisualLine));
						sels++;
					}
				}

				if (direction == CaretVerticalDirection.Up &&
					targetAnchorLine == 0 && targetHeadLine == 0)
				{
					break;
				}

				step++;
			}
		}
		return new(ranges, primaryIndex);
	}

	// Checks if two raw buffer coordinates align vertically
	// This is probably slow, but the easiest way to do this is just to layout the lines without wrapping and then we can trivially compare the visual columns
	private static bool CanAlign(TextContext ctx, Coordinate root, Coordinate other, out int alignedLogicalColumnInOther)
	{
		alignedLogicalColumnInOther = -1;
		var rootLayout = ctx.Lines.GetOrCreate(root.Line);
		var otherLayout = ctx.Lines.GetOrCreate(other.Line);
		var rootVisualCol = rootLayout!.GetVisualCoordinate(root).VisualCol;

		//Binary search for a logical offset with the same root visual col
		int low = 0;
		int high = otherLayout!.GraphemeBoundaries.Count - 1;
		while (low <= high)
		{
			int mid = low + (high - low) / 2;
			var visualCol = otherLayout
				.GetVisualCoordinate(new(mid, other.Line)).VisualCol;

			if (visualCol == rootVisualCol)
			{
				alignedLogicalColumnInOther = mid;
				return true;
			}
			if (visualCol < rootVisualCol)
				low = mid + 1;
			else
				high = mid - 1;
		}
		return false;
	}

	private static Range MoveTo(TextContext ctx, Range range, int offset, bool extend, bool trailVisualLine = false) =>
		extend
			? range.MoveHead(offset, (from, count) => Advance(ctx, from, count), trailVisualLine)
			: new(offset, trailVisualLine);

	private static int? VerticalOffset(TextContext ctx, Range range, CaretVerticalDirection direction, int preferredColumn)
	{
		var pos = ctx.Buffer.GetCoordinate(range.Head);
		pos.TrailVisualLine = range.TrailVisualLine;
		if (ctx.Lines.GetOrCreate(pos.Line) is not { } layout) return null;

		int visualLine = layout.VisualLines.Count > 1 ? layout.GetVisualCoordinate(pos).VisualLine : 0;

		if (direction == CaretVerticalDirection.Up)
		{
			if (visualLine > 0) return OffsetAt(layout, pos.Line, visualLine - 1);
			if (pos.Line == 0) return null;
			var previous = ctx.Lines.GetOrCreate(pos.Line - 1);
			return previous is null ? null : OffsetAt(previous, pos.Line - 1, previous.VisualLines.Count - 1);
		}

		if (visualLine < layout.VisualLines.Count - 1)
		{
			var offset = OffsetAt(layout, pos.Line, visualLine + 1);
			if (offset != range.Head) return offset;
		}
		var nextLine = pos.Line + 1;
		if (nextLine >= ctx.Buffer.LineFeedCount) return null;
		var next = ctx.Lines.GetOrCreate(nextLine);
		return next is null ? null : OffsetAt(next, nextLine, 0);

		int OffsetAt(LineLayout target, int line, int targetVisualLine) =>
			ctx.Buffer.GetOffset(new(target.GetLogicalColumn(new(preferredColumn, targetVisualLine)), line));
	}

	private static ReadOnlySpan<char> GraphemeAt(TextContext ctx, int offset)
	{
		var pos = ctx.Buffer.GetCoordinate(offset);
		return ctx.Lines.GetOrCreate(pos.Line)!.GraphemeAt(pos.Col);
	}

	//TODO: Yes, this entire word selection implmentation is profoundly shitty and illegible and entirely based on trial and error. I will fix it someday maybe.
	private static int? FindNextWordEnd(TextContext ctx, int offset, out int? anchorPos, MotionSubKind motionSubKind)
	{
		anchorPos = null;
		if (offset >= ctx.Buffer.BufferLength)
			return null;
		anchorPos = FindAnchorPos(ctx, offset, MotionKind.NextWordEnd);
		var current = anchorPos.Value;
		if (current >= ctx.Buffer.BufferLength)
			return current;
		var initialToken = CharTokenKind(GraphemeAt(ctx, current));
		var prevOffset = current;
		while (true)
		{
			var next = Advance(ctx, prevOffset, 1);
			if (next >= ctx.Buffer.BufferLength)
				return next;
			var newToken = CharTokenKind(GraphemeAt(ctx, next));
			if (CanEndWordEndScan(ref initialToken, newToken, motionSubKind))
			{
				if (prevOffset != offset) return prevOffset;
				initialToken = newToken;
				prevOffset = next;
				continue;
			}
			prevOffset = next;
		}
	}

	private static int? FindNextWordStart(TextContext ctx, int offset, out int? anchorPos, MotionSubKind motionSubKind)
	{
		anchorPos = null;
		if (offset >= ctx.Buffer.BufferLength) return null;
		anchorPos = FindAnchorPos(ctx, offset, MotionKind.NextWordStart);
		var current = anchorPos.Value;
		if (current >= ctx.Buffer.BufferLength)
			return current;
		var initialToken = CharTokenKind(GraphemeAt(ctx, current));
		var prevOffset = current;
		while (true)
		{
			var next = Advance(ctx, prevOffset, 1);
			if (next >= ctx.Buffer.BufferLength) return next;
			var newToken = CharTokenKind(GraphemeAt(ctx, next));
			if (CanEndNextWordStartScan(ref initialToken, newToken, motionSubKind))
				return prevOffset;

			prevOffset = next;
		}
	}

	private static int? FindCurrentWordStart(TextContext ctx, int offset, out int? anchorPos, MotionSubKind motionSubKind)
	{
		anchorPos = null;
		if (offset == 0) return null;
		anchorPos = FindAnchorPos(ctx, offset, MotionKind.CurrentWordStart);

		//since we're going back we can start from offset instead of anchor pos
		var current = offset;
		if (current == 0) return null;
		var initialToken = CharTokenKind(GraphemeAt(ctx, current));
		var prevOffset = current;
		bool firstIter = true;
		while (true)
		{
			var next = Advance(ctx, prevOffset, -1);
			if (next == 0) return next;
			var newToken = CharTokenKind(GraphemeAt(ctx, next));
			if (firstIter)
			{
				firstIter = false;
				if (initialToken != SelectionTokenKind.Whitespace && newToken != initialToken)
				{
					initialToken = newToken;
					prevOffset = next;
					continue;
				}
			}
			if (CanEndCurrentWordStartScan(ref initialToken, newToken, motionSubKind))
			{
				if (prevOffset != offset) return prevOffset;
				initialToken = newToken;
				prevOffset = next;
				continue;
			}
			prevOffset = next;
		}
	}

	private static int FindAnchorPos(TextContext ctx, int offset, MotionKind motionKind)
	{
		int advance = offset;
		int advanceWidth = motionKind == MotionKind.CurrentWordStart ? -1 : 1;
		var currentToken = CharTokenKind(GraphemeAt(ctx, offset));
		{
			if (currentToken is SelectionTokenKind.Eol)
			{
				while (currentToken is SelectionTokenKind.Eol)
				{
					advance = Advance(ctx, advance, advanceWidth);
					if (advance < 0) return 0;
					if (advance >= ctx.Buffer.BufferLength) return advance;
					currentToken = CharTokenKind(GraphemeAt(ctx, advance));
				}
				return motionKind == MotionKind.CurrentWordStart ? NextGraphemeBoundary(ctx, advance) : advance;
			}
		}
		var next = Advance(ctx, advance, advanceWidth);
		var nextToken = CharTokenKind(GraphemeAt(ctx, next));
		{
			advance = next;
			if (nextToken is SelectionTokenKind.Eol)
			{
				while (nextToken is SelectionTokenKind.Eol)
				{
					advance = Advance(ctx, advance, advanceWidth);
					if (advance < 0) return 0;
					if (advance >= ctx.Buffer.BufferLength) return advance;
					nextToken = CharTokenKind(GraphemeAt(ctx, advance));
				}
				return motionKind == MotionKind.CurrentWordStart ? NextGraphemeBoundary(ctx, advance) : advance;
			}
		}

		if (motionKind is MotionKind.CurrentWordStart)
		{
			//block cursor semantics
			if (currentToken == nextToken || currentToken is SelectionTokenKind.Whitespace) return NextGraphemeBoundary(ctx, offset);
			return NextGraphemeBoundary(ctx, next);
		}
		if (motionKind is MotionKind.NextWordStart)
		{
			if (currentToken == nextToken || nextToken is SelectionTokenKind.Whitespace) return offset;
		}

		if (motionKind == MotionKind.NextWordEnd)
		{
			if (currentToken == SelectionTokenKind.Whitespace || currentToken == nextToken) return offset;
		}
		return next;
	}

	private static bool CanEndCurrentWordStartScan(ref SelectionTokenKind originalToken, SelectionTokenKind newToken, MotionSubKind motionSubKind)
	{
		if (motionSubKind == MotionSubKind.Word)
		{

			if (originalToken != newToken && newToken == SelectionTokenKind.Eol)
			{
				return true;
			}
			if (originalToken == SelectionTokenKind.Whitespace || originalToken == SelectionTokenKind.Eol)
			{
				originalToken = newToken;
				return false;
			}
			if (newToken != originalToken)
			{
				return true;
			}
			return false;
		}
		else
		{
			if (originalToken != newToken && newToken == SelectionTokenKind.Eol)
			{
				return true;
			}
			if (originalToken == SelectionTokenKind.Whitespace || originalToken == SelectionTokenKind.Eol)
			{
				originalToken = newToken;
				return false;
			}
			return newToken == SelectionTokenKind.Whitespace || newToken == SelectionTokenKind.Eol;
		}
	}
	private static bool CanEndNextWordStartScan(ref SelectionTokenKind originalToken, SelectionTokenKind newToken, MotionSubKind motionSubKind)
	{
		if (motionSubKind == MotionSubKind.Word)
		{
			if (newToken == SelectionTokenKind.Whitespace)
			{
				originalToken = newToken;
				return false;
			}
			if (newToken != originalToken) return true;
			return false;
		}
		else
		{
			if (newToken == SelectionTokenKind.Whitespace)
			{
				originalToken = newToken;
				return false;
			}
			return originalToken == SelectionTokenKind.Whitespace || newToken == SelectionTokenKind.Eol;
		}
	}

	private static bool CanEndWordEndScan(ref SelectionTokenKind originalToken, SelectionTokenKind newToken, MotionSubKind motionSubKind)
	{
		if (motionSubKind == MotionSubKind.Word)
		{
			if (newToken == SelectionTokenKind.Whitespace && originalToken != SelectionTokenKind.Whitespace)
			{
				return true;
			}
			if (originalToken == SelectionTokenKind.Whitespace && originalToken != newToken)
			{
				originalToken = newToken;
				return false;
			}
			if (newToken != originalToken) return true;
			return false;
		}
		else
		{
			if (newToken == SelectionTokenKind.Whitespace && originalToken != SelectionTokenKind.Whitespace || newToken == SelectionTokenKind.Eol)
			{
				return true;
			}
			if (originalToken == SelectionTokenKind.Whitespace && originalToken != newToken)
			{
				originalToken = newToken;
				return false;
			}
			if (newToken == SelectionTokenKind.Whitespace && originalToken != newToken) return true;
			return false;
		}
	}

	private static SelectionTokenKind CharTokenKind(ReadOnlySpan<char> grapheme)
	{
		if (grapheme.IsEmpty)
			return SelectionTokenKind.Unknown;
		if (grapheme.SequenceEqual("\n") ||
			grapheme.SequenceEqual("\r") ||
			grapheme.SequenceEqual("\r\n") ||
			grapheme.SequenceEqual("\u000B") ||
			grapheme.SequenceEqual("\u000C") ||
			grapheme.SequenceEqual("\u0085") ||
			grapheme.SequenceEqual("\u2028") ||
			grapheme.SequenceEqual("\u2029"))
			return SelectionTokenKind.Eol;

		if (grapheme.Trim().IsEmpty)
			return SelectionTokenKind.Whitespace;

		var status = Rune.DecodeFromUtf16(
			grapheme,
			out var rune,
			out _);

		if (status != OperationStatus.Done)
			return SelectionTokenKind.Unknown;

		if (Rune.IsLetterOrDigit(rune) || rune.Value == '_')
			return SelectionTokenKind.AlphaNumerical;

		switch (Rune.GetUnicodeCategory(rune))
		{
			case UnicodeCategory.ConnectorPunctuation:
			case UnicodeCategory.DashPunctuation:
			case UnicodeCategory.OpenPunctuation:
			case UnicodeCategory.ClosePunctuation:
			case UnicodeCategory.InitialQuotePunctuation:
			case UnicodeCategory.FinalQuotePunctuation:
			case UnicodeCategory.OtherPunctuation:
			case UnicodeCategory.MathSymbol:
			case UnicodeCategory.CurrencySymbol:
			case UnicodeCategory.ModifierSymbol:
				return SelectionTokenKind.Punctuation;

			default:
				return SelectionTokenKind.Unknown;
		}
	}
}

public enum CaretVerticalDirection
{
	Up,
	Down
}
enum SelectionTokenKind
{
	AlphaNumerical,
	Punctuation,
	Whitespace,
	Eol,
	Unknown,
}
public enum MotionKind
{
	NextWordStart,
	NextWordEnd,
	CurrentWordStart,
}
public enum MotionSubKind
{
	Word,
	WORD,
}

public readonly record struct WordSelectMotion(MotionKind motionKind, MotionSubKind motionSubKind);
