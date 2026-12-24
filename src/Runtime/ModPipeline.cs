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
        public int CompileMs;
        public Assembly Assembly;
        public ModVerdict Verdict;
        public string Error;
    }

    public static class ModPipeline
    {
        public static PipelineResult Process(string modFolder, string[] sources, string assemblyName, string workshopId, string modName, string[] references, Dictionary<string, string> rewrites, string version = null, bool quiet = false)
        {
            var result = new PipelineResult();

            string hash = SafeHash(modFolder);
            string output = Path.Combine(Bootstrap.CacheDir, SafeKey(modFolder, hash, sources) + ".dll");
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
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        var outcome = CompilerHost.Compile(assemblyName, sources, references, output, rewrites);
                        result.CompileMs = (int)watch.ElapsedMilliseconds;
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

            result.Verdict = Protection.Judge(modFolder, hash, sources, assembly, workshopId, modName, version);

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
                if (!Protection.KeptOff(result.Verdict.Hash) && !(quiet && result.Verdict.Status == ModStatus.Dangerous))
                    DangerQueue.Add(modFolder, modName, result.Verdict);
                return result;
            }

            if (assembly != null)
            {
                result.Assembly = Load(assembly, modName);
                result.Loaded = true;
            }
            return result;
        }

        private static readonly HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static Assembly Load(byte[] data, string modName)
        {
            lock (taken)
            {
                if (taken.Count == 0)
                    foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                        taken.Add(loaded.GetName().Name);
                try
                {
                    data = FreshAssembly.Rename(data, taken, Path.GetDirectoryName(Bootstrap.GameDll));
                    taken.Add(FreshAssembly.Name(data));
                }
                catch (Exception e)
                {
                    Log.Warn("Name of " + modName + " not made unique: " + e.Message);
                }
                return Assembly.Load(data);
            }
        }

        private static byte[] ReadCached(string file)
        {
            try
            {
                if (!File.Exists(file))
                    return null;
                byte[] data = File.ReadAllBytes(file);
                if (PeFile.Whole(data))
                    return data;
                Log.Warn("Damaged build removed: " + Path.GetFileName(file));
                File.Delete(file);
                return null;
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

        private static string SafeKey(string folder, string hash, string[] sources)
        {
            try
            {
                return ModJudge.Key(folder, hash, sources);
            }
            catch (Exception e)
            {
                Log.Warn("Key failed for " + folder + ": " + e.Message);
                return Guid.NewGuid().ToString("N");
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
