using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DSPRE.ROMFiles;
using NarcAPI;

namespace DSPRE
{
    public static class RotomTool
    {
        public sealed class Result
        {
            public int ExitCode { get; set; }
            public string Stdout { get; set; }
            public string Stderr { get; set; }
            public bool Success => ExitCode == 0;
            /// <summary>Scripts a whole-project rebuild changed although nobody edited them; their previous binaries were kept.</summary>
            public System.Collections.Generic.List<int> KeptBinaries { get; set; } = new System.Collections.Generic.List<int>();
            /// <summary>Edited scripts that hg-engine builds. The compile kept hg-engine's binaries, so the edits aren't in.</summary>
            public System.Collections.Generic.List<int> HgEngineOwnedEdits { get; } = new System.Collections.Generic.List<int>();
        }

        public static string ProjectRoot => RomInfo.DspreDir?.TrimEnd('\\', '/') ?? "";
        public static string ExePath => DSUtils.ToolPath("rotom");
        public static string LspPath => DSUtils.ToolPath("rotom-lsp");
        public static bool IsAvailable => File.Exists(ExePath);
        public static bool IsLspAvailable => File.Exists(LspPath);

        /// <summary>The command database rotom.toml names under [database], or null when there is none.</summary>
        public static string ProjectDatabaseFile()
        {
            if (string.IsNullOrEmpty(ProjectRoot)) return null;
            string toml = Path.Combine(ProjectRoot, "rotom.toml");
            if (!File.Exists(toml)) return null;
            bool inDatabase = false;
            foreach (string raw in File.ReadLines(toml))
            {
                string line = raw.Trim();
                if (line.StartsWith("[")) { inDatabase = line == "[database]"; continue; }
                if (!inDatabase || !line.StartsWith("default_file")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string value = line.Substring(eq + 1).Trim().Trim('"');
                return Path.Combine(ProjectRoot, value.Replace('/', Path.DirectorySeparatorChar));
            }
            return null;
        }

        // A Rotom project's old database is kept under .rotom/backups.
        public static void ReplaceDatabase(string picked, string target, bool rotom)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (rotom && File.Exists(target))
            {
                string backup = Path.Combine(ProjectRoot, ".rotom", "backups", "custom-database-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                Directory.CreateDirectory(backup);
                PlainFiles.Copy(target, Path.Combine(backup, Path.GetFileName(target)), overwrite: true);
            }
            PlainFiles.Copy(picked, target, overwrite: true);
        }

        public static string WhyNotRotomDatabase(string path)
        {
            try
            {
                using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
                return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                       && doc.RootElement.TryGetProperty("commands", out System.Text.Json.JsonElement commands)
                       && commands.ValueKind == System.Text.Json.JsonValueKind.Object
                    ? null
                    : "That isn't a Rotom command database (it has no \"commands\" list), so the project's database was left as it is.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                return "That file couldn't be read as JSON, so the project's database was left as it is.\n" + ex.Message;
            }
        }

        public static string ReadSource(string path) => File.ReadAllText(path);

        public static List<string> SourceFiles()
        {
            List<string> files = new List<string>();
            foreach (string root in ScriptSourceRoots().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root)) continue;
                files.AddRange(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(path =>
                {
                    string ext = Path.GetExtension(path);
                    return ext.Equals(".rotom", StringComparison.OrdinalIgnoreCase) || ext.Equals(".json", StringComparison.OrdinalIgnoreCase);
                }));
            }
            return files;
        }

        public static void EnsureSourceRoot() => Directory.CreateDirectory(Path.Combine(ProjectRoot, "expanded", "scripts"));

        public static bool HasLegacyScripts() => ScriptSourceRoots().Any(root =>
            Directory.Exists(root) && Directory.EnumerateFiles(root, "*.script", SearchOption.AllDirectories).Any());

        // Empty binaries hold no script (retail Diamond ships one).
        public static List<int> BinariesWithoutSource(ICollection<int> sourced)
        {
            List<int> left = new List<int>();
            foreach (string path in Directory.EnumerateFiles(Filesystem.Scripts))
                if (int.TryParse(Path.GetFileName(path), out int id) && !sourced.Contains(id) && new FileInfo(path).Length > 0)
                    left.Add(id);
            left.Sort();
            return left;
        }

        // One rotom at a time: two project compiles both rewrite compile state and text archives.
        private static readonly System.Threading.SemaphoreSlim OneAtATime = new System.Threading.SemaphoreSlim(1, 1);

        /// <summary>Where the project's script sources live: rotom.toml's source_roots, or the usual folders.</summary>
        public static IEnumerable<string> ScriptSourceRoots()
        {
            string configPath = Path.Combine(ProjectRoot, "rotom.toml");
            if (File.Exists(configPath))
            {
                string config = File.ReadAllText(configPath);
                Match match = Regex.Match(config, @"source_roots\s*=\s*\[(.*?)\]", RegexOptions.Singleline);
                if (match.Success)
                {
                    bool found = false;
                    foreach (Match quoted in Regex.Matches(match.Groups[1].Value, @"""([^""]+)""|'([^']+)'"))
                    {
                        found = true;
                        string path = quoted.Groups[1].Success ? quoted.Groups[1].Value : quoted.Groups[2].Value;
                        yield return Path.IsPathRooted(path) ? path : Path.Combine(ProjectRoot, path);
                    }
                    if (found) yield break;
                }
            }

            foreach (string path in new[]
            {
                Path.Combine(ProjectRoot, "expanded", "scripts"),
                Path.Combine(ProjectRoot, "scripts"),
                Path.Combine(ProjectRoot, ".rotom", "scripts")
            })
            {
                if (Directory.Exists(path)) yield return path;
            }
        }

        public static Task<Result> RunAsync(params string[] args)
        {
            if (args.Length > 0 && args[0] != "init") AddMissingBinaryRoot();
            return RunInAsync(ProjectRoot, args);
        }

        /// <summary>rotom init leaves binary_roots out when it can't find unpacked/scripts, and every decompile then fails.</summary>
        public static void AddMissingBinaryRoot()
        {
            if (string.IsNullOrEmpty(ProjectRoot)) return;
            string toml = Path.Combine(ProjectRoot, "rotom.toml");
            if (!File.Exists(toml) || !Directory.Exists(Path.Combine(ProjectRoot, "unpacked", "scripts"))) return;
            string text = File.ReadAllText(toml);
            if (Regex.IsMatch(text, @"^\s*binary_roots\s*=", RegexOptions.Multiline)) return;
            Match source = Regex.Match(text, @"^[ \t]*source_roots\s*=[^\r\n]*\]", RegexOptions.Multiline);
            if (!source.Success) return;
            text = text.Insert(source.Index + source.Length, (text.Contains("\r\n") ? "\r\n" : "\n") + "binary_roots = [\"unpacked/scripts\"]");
            try
            {
                PlainFiles.WriteText(toml, text, new UTF8Encoding(false));
                AppLogger.Info("Added binary_roots to rotom.toml.");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { AppLogger.Warn("rotom.toml: " + ex.Message); }
        }

        /// <summary>
        /// Runs `rotom init` in the current project and returns its result. Adds the hg-engine flags on success.
        /// </summary>
        public static async Task<Result> InitProjectAsync()
        {
            Result result = await RunAsync("init", "--non-interactive").ConfigureAwait(false);
            if (result.Success) DSPRE.ROMFiles.RotomDatabaseUpdate.OverlayHgEngineFlags();
            return result;
        }

        /// <summary>
        /// hg-engine builds some field scripts from its own source and replaces their members every build. Rotom's
        /// decompiled copies of those are moved out of its source root, so a project compile never rebuilds them
        /// and their binaries stay as hg-engine built them. Common scripts stay in place, because Rotom can't compile
        /// a CallStd without their source. <see cref="CompileProjectAsync"/> keeps their binaries.
        /// </summary>
        public static void SetAsideHgEngineOwnedSources()
        {
            if (!DSPRE.HgEngine.HgEngineProject.IsActive || string.IsNullOrEmpty(ProjectRoot)) return;
            string sources = Path.Combine(ProjectRoot, "expanded", "scripts");
            string aside = Path.Combine(ProjectRoot, ".rotom", "backups", "hg-engine-owned");
            HashSet<int> common = OwnedCommonScripts();
            foreach (int id in DSPRE.HgEngine.HgEngineOwnedFiles.OwnedScriptIds())
            {
                foreach (string ext in new[] { ".rotom", ".json" })
                {
                    string source = Path.Combine(sources, id.ToString("D4") + ext);
                    string kept = Path.Combine(aside, Path.GetFileName(source));
                    string from = common.Contains(id) ? kept : source, to = common.Contains(id) ? source : kept;
                    if (!File.Exists(from) || (common.Contains(id) && File.Exists(to))) continue;
                    try
                    {
                        Directory.CreateDirectory(aside);
                        PlainFiles.Move(from, to, overwrite: true);
                    }
                    catch (IOException ex) { AppLogger.Error("RotomTool.SetAsideHgEngineOwnedSources: " + ex.Message); }
                }
            }
        }

        private static HashSet<int> OwnedCommonScripts() => new HashSet<int>(
            DSPRE.HgEngine.HgEngineOwnedFiles.OwnedScriptIds().Intersect(CommonScriptId.ScriptArchives(RomInfo.GameFamily)));

        private static Dictionary<int, (byte[] Bytes, DateTime Written)> OwnedCommonBinaries()
        {
            Dictionary<int, (byte[] Bytes, DateTime Written)> binaries = new Dictionary<int, (byte[] Bytes, DateTime Written)>();
            if (!DSPRE.HgEngine.HgEngineProject.IsActive) return binaries;
            foreach (int id in OwnedCommonScripts())
            {
                string path = Filesystem.GetScriptPath(id);
                if (File.Exists(path)) binaries[id] = (File.ReadAllBytes(path), File.GetLastWriteTimeUtc(path));
            }
            return binaries;
        }

        private static bool SourceWrittenAfter(int id, DateTime time)
        {
            string sources = Path.Combine(ProjectRoot, "expanded", "scripts");
            return new[] { ".rotom", ".json" }.Select(ext => Path.Combine(sources, id.ToString("D4") + ext))
                .Any(p => File.Exists(p) && File.GetLastWriteTimeUtc(p) > time);
        }

        /// <summary>After a build, gives hg-engine's common scripts to Rotom again when an edit to their source changed
        /// them, so CallStd names the current scripts.</summary>
        public static async Task RefreshHgEngineCommonScriptsAsync()
        {
            if (!DSPRE.HgEngine.HgEngineProject.IsActive) return;
            Narc built = Narc.Open(RomInfo.GameDirs[RomInfo.DirNames.Scripts].packedDir);
            if (built == null) return;
            List<int> changed = new List<int>();
            foreach (int id in OwnedCommonScripts())
            {
                if (id >= built.ElementCount) continue;
                byte[] bytes = built.GetElementBytes(id);
                string path = Filesystem.GetScriptPath(id);
                if (File.Exists(path) && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path))) continue;
                ArchiveMembers.PutBuilt(RomInfo.DirNames.Scripts, id, bytes);
                changed.Add(id);
            }
            await ScriptSourceSync.RefreshAsync(changed).ConfigureAwait(false);
        }

        /// <summary>
        /// Links the current hg-engine project's ARM9 and header metadata into its Rotom folder.
        /// Keeps the links for later commands. Refreshes copies when the system cannot create links.
        /// </summary>
        public static void EnsureProjectMetadata()
        {
            if (!RomInfo.IsHgEngineBaseProject || string.IsNullOrEmpty(ProjectRoot)) return;
            string meta = RomInfo.HgEngineDsRomMetaDir;
            string[] sources = meta != null
                ? new[] { RomInfo.Arm9Path, Path.Combine(meta, "config.yaml"), Path.Combine(meta, "header.yaml") }
                : new[] { RomInfo.Arm9Path, RomInfo.HeaderPath };
            foreach (string source in sources)
            {
                if (!File.Exists(source)) continue;
                string destination = Path.Combine(ProjectRoot, Path.GetFileName(source));
                if (ProjectPaths.Same(source, destination)) continue;
                string target = Path.GetRelativePath(ProjectRoot, source);
                FileInfo file = new FileInfo(destination);
                if (file.LinkTarget == target) continue;
                if (file.Exists || file.LinkTarget != null) DeleteLink(destination);
                try { File.CreateSymbolicLink(destination, target); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is PlatformNotSupportedException)
                {
                    // Windows can require permission to create a link. Refresh the copy before each command.
                    PlainFiles.Copy(source, destination, overwrite: true);
                }
            }
        }

        // Windows can't delete a link Linux made in a WSL checkout, so the checkout's build shell does.
        private static void DeleteLink(string path)
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) when (DSPRE.HgEngine.HgEngineProject.IsActive)
            {
                string posix = $"{DSPRE.HgEngine.HgEngineProject.RepoPathPosix.TrimEnd('/')}/.dspre/{Path.GetFileName(path)}";
                if (!DSPRE.HgEngine.HgEngineBuild.TryRunShell($"rm -f '{posix}'", out _, out string error)) throw new IOException(error);
            }
        }

        /// <summary>
        /// Compiles the project. Waits for pending source regeneration first, or a just-written binary
        /// would be rebuilt from its old source. rotom prints nothing with --json when the project itself
        /// fails to load, so that case is run again without it to get the message.
        /// </summary>
        public static async Task<Result> CompileProjectAsync()
        {
            await DSPRE.ROMFiles.ScriptSourceSync.WhenIdleAsync().ConfigureAwait(false);
            SetAsideHgEngineOwnedSources();
            Dictionary<int, DateTime> archivesBefore = TextArchiveTimes();
            Dictionary<int, (byte[] Bytes, DateTime Written)> commonBinaries = OwnedCommonBinaries();
            RotomRebuildGuard guard = DSPRE.ROMFiles.RotomRebuildGuard.Before(ProjectRoot);
            Result result = await RunAsync("compile", "--json").ConfigureAwait(false);
            if (guard != null) result.KeptBinaries = guard.After();
            // hg-engine builds these from its own source, so its binaries win and an edit made here is reported.
            foreach ((int id, (byte[] bytes, DateTime written)) in commonBinaries)
            {
                string path = Filesystem.GetScriptPath(id);
                if (File.Exists(path) && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path))) continue;
                ArchiveMembers.PutBuilt(RomInfo.DirNames.Scripts, id, bytes);
                if (SourceWrittenAfter(id, written)) result.HgEngineOwnedEdits.Add(id);
            }
            // A compile appends inline messages to the text archives, which open text editors must reload.
            foreach ((int id, DateTime time) in TextArchiveTimes())
                if (!archivesBefore.TryGetValue(id, out DateTime before) || before != time)
                    DSPRE.ROMFiles.TextArchive.RaiseSaved(Compiler, id);
            if (result.Success) AppEvents.RaiseArchiveMemberSaved(RomInfo.DirNames.Scripts);
            if (!result.Success && string.IsNullOrWhiteSpace(result.Stdout))
            {
                Result plain = await RunAsync("compile").ConfigureAwait(false);
                string message = !string.IsNullOrWhiteSpace(plain.Stderr) ? plain.Stderr : plain.Stdout;
                if (!string.IsNullOrWhiteSpace(message)) result.Stderr = message;
            }
            return result;
        }

        /// <summary>The sender of text archive saves a rotom compile made.</summary>
        public static readonly object Compiler = new object();

        private static System.Collections.Generic.Dictionary<int, DateTime> TextArchiveTimes()
        {
            Dictionary<int, DateTime> times = new System.Collections.Generic.Dictionary<int, DateTime>();
            string dir = Path.Combine(ProjectRoot, "expanded", "textArchives");
            if (!Directory.Exists(dir)) return times;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
                if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int id))
                    times[id] = File.GetLastWriteTimeUtc(file);
            return times;
        }

        /// <summary>The compile error rotom reported for this source file, or null when it compiled.</summary>
        public static string FailureFor(Result result, string sourcePath)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.Stdout)) return result?.Success == false ? FormatResult(result) : null;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(result.Stdout);
                if (!doc.RootElement.TryGetProperty("failures", out JsonElement failures)) return null;
                string wanted = Path.GetFullPath(sourcePath);
                foreach (JsonElement failure in failures.EnumerateArray())
                {
                    if (!failure.TryGetProperty("path", out JsonElement path)) continue;
                    string full = Path.GetFullPath(Path.Combine(ProjectRoot, path.GetString() ?? ""));
                    if (!string.Equals(full, wanted, StringComparison.OrdinalIgnoreCase)) continue;
                    return failure.TryGetProperty("error", out JsonElement error) && error.TryGetProperty("details", out JsonElement details)
                        && details.TryGetProperty("message", out JsonElement message) ? message.GetString() : error.ToString();
                }
                return null;
            }
            catch (JsonException) { return result.Success ? null : FormatResult(result); }
        }

        /// <summary>Runs rotom with <paramref name="args"/> in <paramref name="workingDirectory"/> and returns its result.
        /// Prepares ROM metadata when this is the current project.</summary>
        public static async Task<Result> RunInAsync(string workingDirectory, params string[] args)
        {
            if (!IsAvailable)
                throw new FileNotFoundException("rotom wasn't found in DSPRE's Tools folder.", ExePath);

            await OneAtATime.WaitAsync().ConfigureAwait(false);
            using IDisposable quiet = DSPRE.ROMFiles.ProjectSourceWatcher.Hold();
            try
            {
                if (string.Equals(Path.GetFullPath(workingDirectory).TrimEnd('\\', '/'), ProjectRoot, StringComparison.OrdinalIgnoreCase))
                    EnsureProjectMetadata();
                return await RunLockedAsync(workingDirectory, args).ConfigureAwait(false);
            }
            finally { OneAtATime.Release(); }
        }

        private static async Task<Result> RunLockedAsync(string workingDirectory, string[] args)
        {

            using Process process = new Process
            {
                StartInfo =
                {
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    // rotom writes UTF-8; the default console code page garbles its marks and accented names.
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                }
            };

            foreach (string arg in args)
                process.StartInfo.ArgumentList.Add(arg);
            if (!DSUtils.ConfigureToolStartInfo(process.StartInfo, "rotom"))
            {
                string error = DSUtils.ToolAvailabilityError("rotom");
                AppLogger.Error(error);
                return new Result { ExitCode = -1, Stderr = error };
            }

            StringBuilder stdout = new StringBuilder();
            StringBuilder stderr = new StringBuilder();
            process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };

            AppLogger.Info("Running rotom: " + process.StartInfo.FileName + " "
                + string.Join(" ", process.StartInfo.ArgumentList));
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            // StarterPokemonData blocks the UI thread on this, so resuming there would deadlock.
            await process.WaitForExitAsync().ConfigureAwait(false);

            return new Result
            {
                ExitCode = process.ExitCode,
                Stdout = stdout.ToString(),
                Stderr = stderr.ToString()
            };
        }

        /// <summary>"file, line N: message" per failing source, or rotom's own error text when it names none.</summary>
        public static System.Collections.Generic.List<string> FailureLines(Result result)
        {
            List<string> lines = new System.Collections.Generic.List<string>();
            if (result == null || result.Success) return lines;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(result.Stdout ?? "");
                if (doc.RootElement.TryGetProperty("failures", out JsonElement failures) && failures.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement failure in failures.EnumerateArray())
                    {
                        string rel = failure.TryGetProperty("path", out JsonElement p) ? p.GetString() ?? "" : "";
                        string message = null;
                        int start = -1;
                        if (failure.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.Object)
                        {
                            if (error.TryGetProperty("details", out JsonElement details) && details.ValueKind == JsonValueKind.Object)
                            {
                                if (details.TryGetProperty("message", out JsonElement m)) message = m.GetString();
                                if (details.TryGetProperty("span", out JsonElement span) && span.ValueKind == JsonValueKind.Object
                                    && span.TryGetProperty("start", out JsonElement s) && s.TryGetInt32(out int at)) start = at;
                            }
                            if (message == null && error.TryGetProperty("type", out JsonElement type)) message = type.GetString();
                        }
                        string full = Path.GetFullPath(Path.Combine(ProjectRoot, rel));
                        int line = start < 0 ? 0 : LineOfByte(full, start);
                        string shown = ProjectPaths.RelativeKey(ProjectRoot, full);
                        lines.Add(shown + (line > 0 ? ", line " + line : "") + ": " + (message ?? "didn't compile"));
                    }
                }
            }
            catch (JsonException) { /* output that isn't Rotom's JSON report is shown as plain text instead */ }

            if (lines.Count == 0)
            {
                string output = !string.IsNullOrWhiteSpace(result.Stderr) ? result.Stderr : result.Stdout;
                lines.Add(string.IsNullOrWhiteSpace(output) ? $"rotom exited with code {result.ExitCode}." : output.Trim());
            }
            return lines;
        }

        // rotom reports UTF-8 byte offsets into the source file.
        private static int LineOfByte(string path, int byteOffset)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                int line = 1;
                for (int i = 0; i < Math.Min(byteOffset, bytes.Length); i++)
                    if (bytes[i] == (byte)'\n') line++;
                return line;
            }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        public static string FormatResult(Result result)
        {
            if (result == null) return "";
            if (!string.IsNullOrWhiteSpace(result.Stdout))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(result.Stdout);
                    if (doc.RootElement.TryGetProperty("successes", out JsonElement successes)
                        && doc.RootElement.TryGetProperty("failures", out JsonElement failures))
                    {
                        int ok = successes.GetArrayLength();
                        int failed = failures.GetArrayLength();
                        return failed == 0 ? $"{Plural.Of(ok, "file")} compiled." : $"{ok} compiled, {failed} failed.";
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException) { }   // output that isn't Rotom's JSON report is summarised as plain text instead
            }

            string output = !string.IsNullOrWhiteSpace(result.Stderr) ? result.Stderr : result.Stdout;
            return string.IsNullOrWhiteSpace(output) ? $"rotom exited with code {result.ExitCode}." : output.Trim();
        }

        public static string FormatDetails(Result result)
        {
            if (result == null) return "";

            StringBuilder details = new StringBuilder();
            details.AppendLine(FormatResult(result));
            if (!string.IsNullOrWhiteSpace(result.Stderr))
            {
                details.AppendLine();
                details.AppendLine("stderr:");
                details.AppendLine(result.Stderr.Trim());
            }

            bool stdoutSummarizedAsJson = false;
            if (!string.IsNullOrWhiteSpace(result.Stdout))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(result.Stdout);
                    stdoutSummarizedAsJson = doc.RootElement.TryGetProperty("successes", out _)
                        && doc.RootElement.TryGetProperty("failures", out _);
                }
                catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException) { }   // output that isn't Rotom's JSON report is shown as it is
            }

            if (!stdoutSummarizedAsJson && !string.IsNullOrWhiteSpace(result.Stdout))
            {
                details.AppendLine();
                details.AppendLine("stdout:");
                details.AppendLine(result.Stdout.Trim());
            }
            return details.ToString().Trim();
        }
    }
}
