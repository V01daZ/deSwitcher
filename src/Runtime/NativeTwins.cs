using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    internal static class NativeTwins
    {
        private static readonly Dictionary<MethodBase, MethodInfo> twins = new Dictionary<MethodBase, MethodInfo>();
        private static readonly MethodInfo bridge = AccessTools.Method(typeof(NativeTwins), nameof(CallTwin));

        [DllImport("mono-2.0-bdwgc", EntryPoint = "mono_lookup_internal_call", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr Lookup(IntPtr method);

        [DllImport("mono-2.0-bdwgc", EntryPoint = "mono_add_internal_call", CallingConvention = CallingConvention.Cdecl)]
        private static extern void Register(string name, IntPtr call);

        [DllImport("__Internal", EntryPoint = "mono_lookup_internal_call", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr LookupInside(IntPtr method);

        [DllImport("__Internal", EntryPoint = "mono_add_internal_call", CallingConvention = CallingConvention.Cdecl)]
        private static extern void RegisterInside(string name, IntPtr call);

        private static bool IsNative(MethodBase method) =>
            method is MethodInfo && !method.IsGenericMethod && (method.GetMethodImplementationFlags() & MethodImplAttributes.InternalCall) != 0;

        public static void BeforeWrapper(MethodBase original, PatchInfo patchInfo)
        {
            if (original == null || patchInfo == null || !IsNative(original) || patchInfo.transpilers.Any(p => p.PatchMethod == bridge))
                return;
            try
            {
                Twin((MethodInfo)original);
                patchInfo.transpilers = new[] { new Patch(bridge, 0, OwnPatches.NativeOwner, Priority.First, new string[0], new string[0], false) }.Concat(patchInfo.transpilers).ToArray();
            }
            catch (Exception e)
            {
                Log.Warn("Engine method " + original.DeclaringType?.FullName + "." + original.Name + " cannot be patched safely: " + e.Message);
            }
        }

        private static IEnumerable<CodeInstruction> CallTwin(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var given = instructions.ToList();
            if (given.Any(i => i.opcode != OpCodes.Ret && i.opcode != OpCodes.Nop) || !twins.TryGetValue(original, out var twin))
                return given;
            var lines = new List<CodeInstruction>();
            for (int i = 0; i < twin.GetParameters().Length; i++)
                lines.Add(new CodeInstruction(OpCodes.Ldarg, i));
            lines.Add(new CodeInstruction(OpCodes.Call, twin));
            lines.Add(new CodeInstruction(OpCodes.Ret));
            return lines;
        }

        private static MethodInfo Twin(MethodInfo original)
        {
            if (twins.TryGetValue(original, out var known))
                return known;
            bool inside = false;
            IntPtr call;
            try
            {
                call = Lookup(original.MethodHandle.Value);
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                inside = true;
                call = LookupInside(original.MethodHandle.Value);
            }
            if (call == IntPtr.Zero)
                throw new MissingMethodException("no native code");
            string name = "deSwitcherNative" + twins.Count;
            var parameters = original.GetParameters().Select(p => p.ParameterType);
            if (!original.IsStatic)
                parameters = new[] { original.DeclaringType.IsValueType ? original.DeclaringType.MakeByRefType() : original.DeclaringType }.Concat(parameters);
            var type = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run).DefineDynamicModule(name).DefineType(name, TypeAttributes.Public);
            var method = type.DefineMethod(original.Name, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, original.ReturnType, parameters.ToArray());
            method.SetImplementationFlags(MethodImplAttributes.InternalCall);
            if (inside)
                RegisterInside(name + "::" + original.Name, call);
            else
                Register(name + "::" + original.Name, call);
            return twins[original] = type.CreateType().GetMethod(original.Name);
        }
    }
}
