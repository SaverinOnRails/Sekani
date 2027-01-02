using System.Runtime.InteropServices;

namespace Sekani.Integrations.TreeSitter;

internal static class TreeSitterLanguageRegistry
{
	private static readonly Dictionary<SyntaxData, TreeSitterAssets> _loadedAssets = [];
	private static readonly object _cacheLock = new();

	public static TreeSitterAssets? TryGetAssets(SyntaxData? syntaxData)
	{
		if (syntaxData is not { } data)
			return null;

		lock (_cacheLock)
		{
			if (_loadedAssets.TryGetValue(data, out var cached))
				return cached;

			var assets = TryLoadAssets(data);
			if (assets is not null)
				_loadedAssets[data] = assets;
			return assets;
		}
	}

	private static TreeSitterAssets? TryLoadAssets(SyntaxData language)
	{
		nint libraryHandle = nint.Zero;
		TSLanguage? tsLanguage = null;
		TSQuery? highlightQuery = null;
		try
		{
			libraryHandle = NativeLibrary.Load(language.LibraryPath);
			var functionPtr = NativeLibrary.GetExport(
				libraryHandle,
				language.EntryPointSymbol);
			var getLanguage =
				Marshal.GetDelegateForFunctionPointer<GetLanguageDelegate>(
					functionPtr);
			nint languagePtr = getLanguage();
			tsLanguage = new TSLanguage(languagePtr);
			highlightQuery = tsLanguage.query_new(
				File.ReadAllText(language.QueryPath),
				out _,
				out _);
			if (highlightQuery is null)
			{
				tsLanguage.Dispose();
				NativeLibrary.Free(libraryHandle);
				return null;
			}

			return new TreeSitterAssets(tsLanguage, highlightQuery, new HighlightPredicates(highlightQuery), libraryHandle);
		}
		catch (Exception e)
		{
			Console.WriteLine(e);
			highlightQuery?.Dispose();
			tsLanguage?.Dispose();
			if (libraryHandle != nint.Zero)
				NativeLibrary.Free(libraryHandle);
			return null;
		}
	}
}

internal sealed record TreeSitterAssets(
	TSLanguage Language,
	TSQuery HighlightQuery,
	HighlightPredicates Predicates,
	nint LibraryHandle);

public record struct SyntaxData(string LibraryPath,
	string EntryPointSymbol,
	string QueryPath);


