using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public sealed class PipelineResult
    {
        public bool Loaded;
        public bool Compiled;
        public Assembly Assembly;
        public ModVerdict Verdict;
        public string Error;
    }

    public static class ModPipeline
    {
        public static PipelineResult Process(string modFolder, string[] sources, string assemblyName, string workshopId, string modName, bool fromWorkshop, string[] references, Dictionary<string, string> rewrites)
        {
            var result = new PipelineResult();

            if (fromWorkshop)
            {
                result.Error = "Workshop mods stay disabled";
                return result;
            }

            string hash = SafeHash(modFolder);
            string output = Path.Combine(Bootstrap.CacheDir, hash + ".dll");
            byte[] assembly = null;

            if (sources != null && sources.Length > 0)
            {
                assembly = ReadCached(output);
                if (assembly == null)
                {
                    string failure = output + ".failed";
                    string error = ReadFailure(failure);
                    if (error == null)
                    {
                        var outcome = CompilerHost.Compile(assemblyName, sources, references, output, rewrites);
                        if (outcome.Ok)
                        {
                            assembly = File.ReadAllBytes(output);
                            result.Compiled = true;
                        }
                        else
                        {
                            error = string.Join("\n", outcome.Errors);
                            if (outcome.SourceErrors)
                                SaveFailure(failure, error);
                        }
                    }
                    if (assembly == null)
                    {
                        result.Error = error;
                        result.Verdict = new ModVerdict { Status = ModStatus.Clean, Findings = new Finding[0], Hash = hash };
                        return result;
                    }
                    hash = SafeHash(modFolder);
                }
            }

            var findings = new List<Finding>(assembly != null ? CodeScanner.Scan(assembly) : new Finding[0]);
            if (!Guard.Lists.Catalog.Mods.ContainsKey(hash) && !Guard.State.TrustedHashes.Contains(hash))
                findings.AddRange(SafeBundledScan(modFolder));
            result.Verdict = Verdict.Evaluate(hash, workshopId, modName, findings, Guard.Lists, Guard.State);

            if (result.Verdict.MayLoad
                && ModIntegrity.Check(modFolder, modName, hash, Guard.Lists) == IntegrityStatus.Tampered)
                result.Verdict = new ModVerdict
                {
                    Status = ModStatus.Tampered,
                    Hash = hash,
                    Reason = "integrity",
                    Findings = result.Verdict.Findings
                };

            if (!result.Verdict.MayLoad)
            {
                Log.Warn("Blocked " + modName + " (" + result.Verdict.Status + ")");
                DangerQueue.Add(modFolder, modName, result.Verdict);
                return result;
            }

            if (assembly != null)
            {
                result.Assembly = Assembly.Load(assembly);
                result.Loaded = true;
            }
            return result;
        }

        private static byte[] ReadCached(string file)
        {
            try
            {
                byte[] data = File.Exists(file) ? File.ReadAllBytes(file) : null;
                return data != null && data.Length > 2 && data[0] == 'M' && data[1] == 'Z' ? data : null;
            }
            catch (Exception e)
            {
                Log.Warn("Cached build not read: " + e.Message);
                return null;
            }
        }

        private static string ReadFailure(string file)
        {
            try
            {
                string text = File.Exists(file) ? File.ReadAllText(file) : null;
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch
            {
                return null;
            }
        }

        private static void SaveFailure(string file, string error)
        {
            try
            {
                File.WriteAllText(file, error);
            }
            catch
            {
            }
        }

        private static IReadOnlyList<Finding> SafeBundledScan(string folder)
        {
            try
            {
                return CodeScanner.ScanBundled(folder);
            }
            catch (Exception e)
            {
                return new[] { new Finding("unreadable", Severity.Dangerous, "bundled dll scan failed: " + e.Message) };
            }
        }

        private static string SafeHash(string folder)
        {
            try
            {
                return ModHash.Compute(folder);
            }
            catch (Exception e)
            {
                Log.Warn("Hash failed for " + folder + ": " + e.Message);
                return Guid.NewGuid().ToString("N");
            }
        }
    }
}
