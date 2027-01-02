using Sekani.EditorCore.Config;
using Sekani.Integrations.LanguageServer;
using Sekani.Integrations.TreeSitter;

namespace Sekani.EditorCore;

public readonly record struct FilePreviewTarget(string Path, LSPTextRange? Focus = null);

public sealed record PreviewLine(LineLayout Layout, SyntaxLine? Syntax)
{
	private const int MaxLength = 500;
	private const int TabSize = 4;

	internal static PreviewLine Create(string text, SyntaxLine? syntax)
	{
		text = text.TrimEnd('\n');
		if (text.Length > MaxLength)
			text = text[..(char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];
		return new(new LineLayout(text, TabSize, wrap: false, maxVisualColsPerLine: 0), syntax);
	}
}

public sealed record TextPreviewContent(
	IReadOnlyList<PreviewLine> Lines,
	int FirstLine = 0,
	LSPTextRange? Focus = null)
{
	private const int Radius = 50;

	public static TextPreviewContent Message(string text) => new([PreviewLine.Create(text, null)]);

	public static TextPreviewContent FromText(string text, string? language, ConfigManager config)
	{
		SyntaxData? syntaxData = null;
		if (language is not null && config.GetSyntaxDataByName(language) is SyntaxData data)
			syntaxData = data;

		using var source = new PreviewSource(text, syntaxData);
		return source.Slice(0, source.LineCount, null);
	}

	public static TextPreviewContent FromDocument(SekaniDocument document, LSPTextRange? focus)
	{
		var (first, end) = WindowAround(focus, document.LineCount);
		var syntax = document.Syntax;
		var lines = new List<PreviewLine>(end - first);
		for (int line = first; line < end; line++)
			lines.Add(PreviewLine.Create(document.GetLineText(line), syntax?.GetOrCreate(line)));
		return new(lines, first, focus);
	}

	internal static (int First, int End) WindowAround(LSPTextRange? focus, int lineCount)
	{
		var center = Math.Clamp(focus?.Start.Line ?? 0, 0, lineCount - 1);
		return (Math.Max(0, center - Radius), Math.Min(lineCount, center + Radius + 1));
	}
}
