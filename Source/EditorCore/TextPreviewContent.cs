using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;
using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore;

public readonly record struct FilePreviewTarget(string Path, LSPTextRange? Focus = null);

public sealed record PreviewLogicalLine(string Text, SyntaxLine? Syntax)
{
	private const int MaxLength = 5000;

	internal static PreviewLogicalLine Create(string text, SyntaxLine? syntax)
	{
		text = text.TrimEnd('\n');
		if (text.Length > MaxLength)
			text = text[..(char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];
		return new(text, syntax);
	}
}

public sealed record TextPreviewContent(
	IReadOnlyList<PreviewLogicalLine> Lines,
	int FirstLine = 0,
	LSPTextRange? Focus = null)
{
	private const int Radius = 50;

	public static TextPreviewContent Message(string text) => new([PreviewLogicalLine.Create(text, null)]);


	public static TextPreviewContent FromDocument(SekaniDocument document, LSPTextRange? focus)
	{
		var (first, end) = WindowAround(focus, document.LineCount);
		var syntax = document.Syntax;
		var lines = new List<PreviewLogicalLine>(end - first);
		for (int line = first; line < end; line++)
			lines.Add(PreviewLogicalLine.Create(document.GetLineText(line), syntax?.GetOrCreate(line)));
		return new(lines, first, focus);
	}

	//TextPreview control works out the final positioning, but in any case it will always be between First and Last.
	internal static (int First, int Last) WindowAround(LSPTextRange? focus, int lineCount)
	{
		var center = Math.Clamp(focus?.Start.Line ?? 0, 0, lineCount - 1);
		return (Math.Max(0, center - Radius), Math.Min(lineCount, center + Radius + 1));
	}
}
