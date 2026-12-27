using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Runtime
{
    public sealed class CompileOutcome
    {
        public bool Ok;
        public bool SourceErrors;
        public List<string> Errors = new List<string>();
    }

    public static class CompilerHost
    {
        public static readonly int Workers = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));

        private const int TimeoutMs = 120000;

        private static readonly ConcurrentBag<Worker> Idle = new ConcurrentBag<Worker>();
        private static readonly SemaphoreSlim Slots = new SemaphoreSlim(Workers, Workers);
        private static readonly ConcurrentDictionary<string, object> OutputLocks = new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private static int nextId;
        private static volatile bool answered;
        private static volatile bool inGame = InGameCompiler.Wine != null;

        public static string ExePath => Path.Combine(Bootstrap.HomeDir, "Compiler", "deSwitcher.Compiler.exe");

        public static CompileOutcome Compile(string assemblyName, string[] sources, string[] references, string output, Dictionary<string, string> rewrites)
        {
            lock (OutputLocks.GetOrAdd(output, _ => new object()))
            {
                Slots.Wait();
                Worker worker = null;
                try
                {
                    if (inGame)
                        return InGameCompiler.Compile(assemblyName, sources, references, output, rewrites);
                    if (!Idle.TryTake(out worker))
                        worker = new Worker();
                    var outcome = worker.Compile(assemblyName, sources, references, output, rewrites);
                    if (outcome != null)
                    {
                        answered = true;
                        return outcome;
                    }
                    if (answered)
                        return new CompileOutcome { Errors = { "deSwitcher: the compiler stopped on this mod. Press Check in the mods menu to try again" } };
                    inGame = true;
                    return InGameCompiler.Compile(assemblyName, sources, references, output, rewrites);
                }
                finally
                {
                    if (worker != null)
                        Idle.Add(worker);
                    Slots.Release();
                }
            }
        }

        public static void Stop()
        {
            while (Idle.TryTake(out var worker))
                worker.Stop();
        }

        private sealed class Worker
        {
            private Process process;
            private StreamWriter input;

            public CompileOutcome Compile(string assemblyName, string[] sources, string[] references, string output, Dictionary<string, string> rewrites)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        EnsureStarted();
                        var request = new JObject
                        {
                            ["Id"] = Interlocked.Increment(ref nextId),
                            ["AssemblyName"] = assemblyName,
                            ["Sources"] = new JArray(sources),
                            ["References"] = new JArray(references),
                            ["Output"] = output,
                            ["Rewrites"] = rewrites == null ? null : JObject.FromObject(rewrites),
                        };
                        input.WriteLine(request.ToString(Formatting.None));
                        string line = ReadReply();
                        if (line == null)
                            throw new IOException("compiler exited");
                        var reply = JObject.Parse(line);
                        if ((bool?)reply["Broken"] == true)
                        {
                            Log.Warn("Compiler cannot work on this Windows: " + reply["Errors"]);
                            Stop();
                            return null;
                        }
                        var outcome = new CompileOutcome { Ok = (bool)reply["Ok"] };
                        if (reply["Errors"] is JArray errors)
                            foreach (var e in errors)
                                outcome.Errors.Add((string)e);
                        outcome.SourceErrors = !outcome.Ok && (bool?)reply["SourceErrors"] == true;
                        return outcome;
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Compiler call failed: " + e.Message);
                        Stop();
                    }
                }
                return null;
            }

            private string ReadReply()
            {
                var current = process;
                bool late = false;
                using (new Timer(_ =>
                {
                    late = true;
                    try
                    {
                        current.Kill();
                    }
                    catch
                    {
                    }
                }, null, TimeoutMs, Timeout.Infinite))
                {
                    string line = current.StandardOutput.ReadLine();
                    if (line == null && late)
                        throw new TimeoutException("no answer in " + TimeoutMs / 1000 + " s");
                    return line;
                }
            }

            public void Stop()
            {
                try
                {
                    if (process != null && !process.HasExited)
                    {
                        input.Close();
                        if (!process.WaitForExit(2000))
                            process.Kill();
                    }
                }
                catch
                {
                }
                process = null;
                input = null;
            }

            private void EnsureStarted()
            {
                if (process != null && !process.HasExited)
                    return;
                if (!File.Exists(ExePath))
                    throw new FileNotFoundException("missing " + ExePath);
                var utf8 = new UTF8Encoding(false);
                var info = new ProcessStartInfo(ExePath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    WorkingDirectory = Path.GetDirectoryName(ExePath),
                    StandardOutputEncoding = utf8,
                };
                process = Process.Start(info);
                input = new StreamWriter(process.StandardInput.BaseStream, utf8) { AutoFlush = true };
            }
        }
    }
}
