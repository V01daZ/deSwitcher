using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DeSwitcher.Runtime
{
    internal static class InGameCompiler
    {
        public static readonly string Wine = WineVersion();

        private static readonly object Gate = new object();
        private static Type request;
        private static MethodInfo compile;

        private static string Dir => Path.GetDirectoryName(CompilerHost.ExePath);

        public static CompileOutcome Compile(string assemblyName, string[] sources, string[] references, string output, Dictionary<string, string> rewrites)
        {
            try
            {
                Load();
                object ask = Activator.CreateInstance(request);
                Set(ask, "AssemblyName", assemblyName);
                Set(ask, "Sources", sources);
                Set(ask, "References", references);
                Set(ask, "Output", output);
                Set(ask, "Rewrites", rewrites);
                object reply = compile.Invoke(null, new[] { ask });
                var outcome = new CompileOutcome { Ok = (bool)Get(reply, "Ok") };
                outcome.SourceErrors = !outcome.Ok && (bool)Get(reply, "SourceErrors");
                outcome.Errors.AddRange(((IEnumerable)Get(reply, "Errors")).Cast<string>());
                return outcome;
            }
            catch (Exception e)
            {
                var cause = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Log.Warn("In-game compiler failed: " + cause);
                return new CompileOutcome { Errors = { "deSwitcher compiler is not available: " + cause.Message } };
            }
        }

        private static void Load()
        {
            lock (Gate)
            {
                if (compile != null)
                    return;
                AppDomain.CurrentDomain.AssemblyResolve += (_, args) => Find(args.Name);
                var type = Assembly.LoadFrom(CompilerHost.ExePath).GetType("DeSwitcher.Compiler.Program", true);
                var method = type.GetMethod("Compile");
                request = method.GetParameters()[0].ParameterType;
                compile = method;
                Log.Info("Mods are compiled inside the game");
            }
        }

        private static Assembly Find(string fullName)
        {
            string file = Path.Combine(Dir, new AssemblyName(fullName).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        }

        private static void Set(object target, string field, object value) => target.GetType().GetField(field).SetValue(target, value);

        private static object Get(object target, string field) => target.GetType().GetField(field).GetValue(target);

        private static string WineVersion()
        {
            try
            {
                var version = GetProcAddress(GetModuleHandleW("ntdll.dll"), "wine_get_version");
                return version == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(Marshal.GetDelegateForFunctionPointer<Version>(version)());
            }
            catch
            {
                return null;
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Version();

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);

        [DllImport("kernel32", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
    }
}
