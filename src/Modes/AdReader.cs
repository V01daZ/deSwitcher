using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DeSwitcher.Core;
using HarmonyLib;
using UnityEngine.Events;

namespace DeSwitcher.Modes
{
    internal static class AdReader
    {
        private const int Deep = 4, Most = 400;
        private static int left;

        private sealed class Known
        {
            public readonly AdButton Button = new AdButton();
            public readonly List<FieldInfo> Captured = new List<FieldInfo>(), Handlers = new List<FieldInfo>();
            public bool Lookup, Runs;
        }

        private static readonly Dictionary<MethodBase, Known> known = new Dictionary<MethodBase, Known>();

        private static readonly HashSet<string> Quiet = new HashSet<string>(StringComparer.Ordinal)
        {
            "DialogButton", "UISoundBehaviour", "NotificationControllerBehaviour", "System.String", "System.Object", "System.Text.StringBuilder", "System.Action",
            "UnityEngine.Events.UnityAction", "System.Delegate", "System.Type", "System.Runtime.CompilerServices.RuntimeHelpers", "UnityEngine.Debug"
        };

        private static readonly HashSet<string> Openers = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Application::OpenURL", "Utils::OpenURL", "Steamworks.SteamFriends::OpenWebOverlay"
        };

        private static readonly HashSet<string> Writes = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.PlayerPrefs", "UnityEngine.Object::Destroy", "UnityEngine.Object::DestroyImmediate", "UnityEngine.Behaviour::set_enabled", "UnityEngine.Time::set_timeScale",
            "Global::AddUiBlocker", "Global::RemoveUiBlocker"
        };

        public static AdButton Of(IEnumerable<UnityAction> actions)
        {
            var all = new AdButton();
            foreach (var action in actions ?? new UnityAction[0])
                if (action != null)
                    foreach (var one in action.GetInvocationList())
                        Add(all, Of(one));
            return all;
        }

        public static AdButton Of(Delegate one, int level = 0)
        {
            var read = Read(one.Method, 0, new HashSet<MethodBase>());
            var button = new AdButton { Opens = read.Button.Opens, Unknown = read.Button.Unknown, State = read.Button.State, Windows = read.Button.Windows };
            button.Links.AddRange(read.Button.Links);
            foreach (var field in read.Captured)
                try
                {
                    if (field.IsStatic || one.Target != null && field.DeclaringType.IsInstanceOfType(one.Target))
                        if (field.GetValue(field.IsStatic ? null : one.Target) is string text && AdRules.IsLink(text))
                            button.Links.Add(text);
                }
                catch (Exception)
                {
                    button.Unknown = true;
                }
            if (read.Runs)
                foreach (var field in read.Handlers)
                    Follow(field, one.Target, button, level);
            if (button.Opens && button.Links.Count == 0)
                button.Unknown = true;
            return button;
        }

        private static void Follow(FieldInfo field, object target, AdButton button, int level)
        {
            if (!field.IsStatic && (target == null || !field.DeclaringType.IsInstanceOfType(target)))
                return;
            if (!(field.GetValue(field.IsStatic ? null : target) is Delegate handler))
                return;
            if (level >= Deep)
                button.Unknown = true;
            else
                foreach (var one in handler.GetInvocationList())
                    Add(button, Of(one, level + 1));
        }

        private static void Add(AdButton to, AdButton from)
        {
            to.Links.AddRange(from.Links);
            to.Opens |= from.Opens;
            to.Unknown |= from.Unknown;
            to.State |= from.State;
            to.Windows |= from.Windows;
        }

        private static Known Read(MethodBase method, int depth, HashSet<MethodBase> path)
        {
            if (known.TryGetValue(method, out var ready))
                return ready;
            var found = new Known();
            if (depth == 0)
                left = Most;
            if (depth > Deep || --left < 0 || !path.Add(method))
            {
                found.Button.Unknown = true;
                return found;
            }
            try
            {
                bool invokes = false;
                foreach (var line in PatchProcessor.ReadMethodBody(method))
                {
                    if (line.Value is string text)
                    {
                        if (AdRules.IsLink(text))
                            found.Button.Links.Add(text);
                        else if (text == "OpenURL")
                            found.Lookup = true;
                    }
                    else if (line.Value is FieldInfo field)
                    {
                        if (line.Key == OpCodes.Stfld || line.Key == OpCodes.Stsfld)
                            found.Button.State |= !IsCached(field);
                        else if (field.FieldType == typeof(string))
                            found.Captured.Add(field);
                        else if (typeof(Delegate).IsAssignableFrom(field.FieldType) && !IsCached(field))
                            found.Handlers.Add(field);
                    }
                    else if (line.Value is MethodBase called && line.Key != OpCodes.Ldftn && line.Key != OpCodes.Ldvirtftn)
                        Call(called, method, depth, path, found, ref invokes);
                }
                if (invokes)
                {
                    if (found.Lookup)
                        found.Button.Opens = true;
                    else
                        found.Button.Unknown = true;
                }
            }
            catch (Exception)
            {
                found.Button.Unknown = true;
            }
            path.Remove(method);
            if (depth == 0)
                known[method] = found;
            return found;
        }

        private static bool IsCached(FieldInfo field) => field.IsStatic && typeof(Delegate).IsAssignableFrom(field.FieldType);

        private static void Call(MethodBase called, MethodBase from, int depth, HashSet<MethodBase> path, Known found, ref bool invokes)
        {
            string type = called.DeclaringType?.FullName ?? "", name = type + "::" + called.Name;
            var button = found.Button;
            found.Runs |= called.Name == "Invoke" && typeof(Delegate).IsAssignableFrom(called.DeclaringType);
            if (Openers.Contains(name))
                button.Opens = true;
            else if (called.DeclaringType?.Assembly == from.DeclaringType?.Assembly)
            {
                var inner = Read(called, depth + 1, path);
                Add(button, inner.Button);
                found.Captured.AddRange(inner.Captured.Where(f => f.IsStatic));
            }
            else if (type == "DialogBoxManager" || type == "DialogBox")
                button.Windows = true;
            else if (name == "UnityEngine.GameObject::SetActive")
                button.Windows = button.State = true;
            else if (called.Name == "Invoke" && typeof(MethodBase).IsAssignableFrom(called.DeclaringType))
                invokes = true;
            else if (Writes.Contains(type) || Writes.Contains(name))
                button.State |= !called.Name.StartsWith("Get", StringComparison.Ordinal) && !called.Name.StartsWith("Has", StringComparison.Ordinal);
            else if (!Quiet.Contains(type) && name != "ModAPI::Notify" && !(type == "UnityEngine.Object" && called.Name.StartsWith("op_", StringComparison.Ordinal)) && !(called.Name.StartsWith("get_", StringComparison.Ordinal) && (type.StartsWith("UnityEngine.", StringComparison.Ordinal) || type.StartsWith("System.", StringComparison.Ordinal) || type == "Global")))
                button.Unknown = true;
        }
    }
}
