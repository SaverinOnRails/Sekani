using System.Diagnostics;

namespace Sekani.EditorCore.Config;

/// <summary>
/// Fetches a pinned tree-sitter grammar from git, compiles it into a shared library
/// and installs its query files where <see cref="ConfigManager"/> expects them.
/// </summary>
internal sealed class GrammarInstaller(SekaniPaths paths)
{
	public async Task<GrammarInstallResult> InstallAsync(Grammar grammar, CancellationToken ct = default)
	{
		if (string.IsNullOrWhiteSpace(grammar.Source.Git) || string.IsNullOrWhiteSpace(grammar.Source.Rev))
			return new GrammarError($"Grammar '{grammar.Name}' has no git source/rev configured.");

		try
		{
			var sourceDir = paths.TreeSitterSourceDir(grammar.Name);
			await FetchAsync(grammar.Source, sourceDir, ct);

			var entry = TreeSitterManifest.TryLoad(sourceDir)?.Find(grammar.Name);
			var grammarRoot = entry is null ? sourceDir : Path.Join(sourceDir, entry.Path);

			await CompileAsync(grammar.Name, grammarRoot, ct);

			if (entry?.Highlights is not null)
				InstallQueriesFromManifest(grammar.Name, sourceDir, entry);
			else
				InstallQueries(grammar.Name, Path.Join(grammarRoot, "queries"));

			return paths.SyntaxDataFor(grammar.Name);
		}
		catch (OperationCanceledException) { throw; }
		catch (Exception e)
		{
			return new GrammarError($"Installing grammar '{grammar.Name}' failed: {e.Message}");
		}
	}

	// ---- fetch ---------------------------------------------------------------

	private static async Task FetchAsync(GrammarSource source, string dir, CancellationToken ct)
	{
		Directory.CreateDirectory(dir);

		if (Directory.Exists(Path.Join(dir, ".git")))
		{
			// Already checked out at the pinned rev → nothing to download.
			try
			{
				var head = (await RunAsync("git", ["rev-parse", "HEAD"], dir, ct)).Trim();
				if (head == source.Rev) return;
			}
			catch (InvalidOperationException) { /* empty repo, fall through */ }
			await RunAsync("git", ["remote", "set-url", "origin", source.Git], dir, ct);
		}
		else
		{
			await RunAsync("git", ["init", "--quiet"], dir, ct);
			await RunAsync("git", ["remote", "add", "origin", source.Git], dir, ct);
		}

		// Shallow-fetch just the pinned commit (GitHub allows fetching by SHA).
		await RunAsync("git", ["fetch", "--depth", "1", "--quiet", "origin", source.Rev], dir, ct);
		await RunAsync("git", ["checkout", "--force", "--quiet", "FETCH_HEAD"], dir, ct);
	}

	// ---- compile -------------------------------------------------------------

	private async Task CompileAsync(string language, string grammarRoot, CancellationToken ct)
	{
		var src = Path.Join(grammarRoot, "src");
		var parser = Path.Join(src, "parser.c");
		if (!File.Exists(parser))
			throw new FileNotFoundException(
				"src/parser.c not found (this repo may not commit generated sources).", parser);

		var buildDir = paths.TreeSitterBuildDir(language);
		Directory.CreateDirectory(buildDir);

		var objects = new List<string> { await CompileObjectAsync("cc", parser, src, buildDir, [], ct) };
		var usesCxx = false;

		var cScanner = Path.Join(src, "scanner.c");
		var cxxScanner = Path.Join(src, "scanner.cc");
		if (File.Exists(cScanner))
		{
			objects.Add(await CompileObjectAsync("cc", cScanner, src, buildDir, [], ct));
		}
		else if (File.Exists(cxxScanner))
		{
			usesCxx = true; // older grammars; link with c++ so libstdc++ comes along
			objects.Add(await CompileObjectAsync("c++", cxxScanner, src, buildDir, ["-std=c++14"], ct));
		}

		var output = paths.GrammarLibrary(language);
		Directory.CreateDirectory(Path.GetDirectoryName(output)!);
		var temp = output + ".tmp";

		await RunAsync(usesCxx ? "c++" : "cc", ["-shared", "-o", temp, .. objects], buildDir, ct);

		// Rename over the old file: on Linux an already-loaded .so keeps its old inode, so this is safe.
		File.Move(temp, output, overwrite: true);
	}

	private static async Task<string> CompileObjectAsync(
		string compiler, string sourceFile, string includeDir, string buildDir,
		string[] extraArgs, CancellationToken ct)
	{
		var obj = Path.Join(buildDir, Path.GetFileNameWithoutExtension(sourceFile) + ".o");
		await RunAsync(compiler,
			["-c", "-O2", "-fPIC", "-I", includeDir, .. extraArgs, "-o", obj, sourceFile],
			buildDir, ct);
		return obj;
	}

	// ---- queries -------------------------------------------------------------

	private void InstallQueries(string language, string queriesRoot)
	{
		// Some repos use queries/<lang>/*.scm instead of queries/*.scm
		var nested = Path.Join(queriesRoot, language);
		var from = Directory.Exists(nested) ? nested : queriesRoot;

		if (!File.Exists(Path.Join(from, "highlights.scm")))
			throw new FileNotFoundException($"No highlights.scm found in {from}.");

		var dest = paths.TreeSitterQueriesDir(language);
		Directory.CreateDirectory(dest);
		foreach (var file in Directory.EnumerateFiles(from, "*.scm"))
			File.Copy(file, Path.Join(dest, Path.GetFileName(file)), overwrite: true);
	}

	// Manifest query paths are relative to the repo root, and a list means the files are concatenated in order.
	private void InstallQueriesFromManifest(string language, string repoRoot, TreeSitterManifestGrammar entry)
	{
		var dest = paths.TreeSitterQueriesDir(language);
		Directory.CreateDirectory(dest);

		foreach (var (kind, files) in entry.Queries())
		{
			var parts = new List<string>();
			foreach (var relative in files)
			{
				var full = Path.Join(repoRoot, relative);
				if (File.Exists(full))
					parts.Add(File.ReadAllText(full));
				// else
				// 	Console.WriteLine($"[grammar] {language}: {kind} query '{relative}' not found, skipping");
			}

			if (parts.Count > 0)
				File.WriteAllText(Path.Join(dest, $"{kind}.scm"), string.Join('\n', parts));
			else if (kind == "highlights")
				throw new FileNotFoundException($"None of the highlights queries listed in tree-sitter.json exist for '{language}'.");
		}
	}

	// ---- process helper ------------------------------------------------------

	private static async Task<string> RunAsync(string fileName, IEnumerable<string> args, string workingDir, CancellationToken ct)
	{
		var psi = new ProcessStartInfo(fileName)
		{
			WorkingDirectory = workingDir,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (var a in args) psi.ArgumentList.Add(a);
		psi.Environment["GIT_TERMINAL_PROMPT"] = "0"; // never hang waiting for credentials

		using var process = Process.Start(psi)
			?? throw new InvalidOperationException($"Could not start '{fileName}'.");
		var stdout = process.StandardOutput.ReadToEndAsync(ct);
		var stderr = process.StandardError.ReadToEndAsync(ct);
		try
		{
			await process.WaitForExitAsync(ct);
		}
		catch (OperationCanceledException)
		{
			process.Kill(entireProcessTree: true);
			throw;
		}

		if (process.ExitCode != 0)
			throw new InvalidOperationException(
				$"`{fileName} {string.Join(' ', psi.ArgumentList)}` exited {process.ExitCode}: {(await stderr).Trim()}");
		return await stdout;
	}
}
