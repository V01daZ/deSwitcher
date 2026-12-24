using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DeSwitcher.Core
{
    public static class CodeScanner
    {
        public static IReadOnlyList<Finding> ScanBundled(string modFolder)
        {
            var findings = new List<Finding>();
            string root = Path.GetFullPath(modFolder);
            foreach (string dll in SafeDir.EnumerateFiles(root, "*.dll"))
            {
                string rel = dll.Substring(root.Length).TrimStart('\\', '/');
                if (ModHash.IsExcluded(rel))
                    continue;
                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(dll);
                }
                catch (Exception e)
                {
                    findings.Add(new Finding("unreadable", Severity.Dangerous, rel + ": " + e.GetType().Name));
                    continue;
                }
                foreach (var f in Scan(bytes))
                    findings.Add(new Finding(f.RuleId, f.Severity, rel + ": " + f.Detail));
            }
            return findings;
        }

        public static IReadOnlyList<Finding> Scan(byte[] assembly)
        {
            var findings = new List<Finding>();
            ModuleDefinition module;
            try
            {
                module = ModuleDefinition.ReadModule(new MemoryStream(assembly), new ReaderParameters { ReadSymbols = false, InMemory = true });
            }
            catch (Exception e)
            {
                findings.Add(new Finding("unreadable", Severity.Dangerous, e.GetType().Name));
                return findings;
            }

            using (module)
            {
                foreach (var native in module.ModuleReferences)
                    findings.Add(new Finding("pinvoke", Severity.Dangerous, native.Name));

                var seen = new ModuleTraits();
                foreach (var type in module.GetTypes())
                {
                    ScanAttributes(type, type.FullName, findings);
                    foreach (var field in type.Fields)
                        ScanAttributes(field, type.FullName + "." + field.Name, findings);
                    foreach (var property in type.Properties)
                        ScanAttributes(property, type.FullName + "." + property.Name, findings);
                    foreach (var method in type.Methods)
                        ScanMethod(method, findings, seen);
                }
                seen.Report(findings);

                ScanNames(module, findings);
            }

            return findings
                .GroupBy(f => f.RuleId + "|" + f.Severity + "|" + Where(f.Detail))
                .Select(g => g.Count() == 1 ? g.First() : new Finding(g.First().RuleId, g.First().Severity, g.First().Detail + " (+" + (g.Count() - 1) + ")"))
                .OrderByDescending(f => f.Severity)
                .ThenBy(f => f.RuleId, StringComparer.Ordinal)
                .ThenBy(f => f.Detail, StringComparer.Ordinal)
                .ToList();
        }

        private static void ScanAttributes(ICustomAttributeProvider owner, string where, List<Finding> findings)
        {
            if (!owner.HasCustomAttributes)
                return;
            foreach (var attribute in owner.CustomAttributes)
            {
                try
                {
                    foreach (var named in attribute.Properties.Concat(attribute.Fields))
                        if (ScanRules.TypeNameSettings.Contains(named.Name) && !(named.Argument.Value is int off && off == 0))
                            findings.Add(new Finding("serialization", Severity.Dangerous, attribute.AttributeType.Name + "." + named.Name + " @ " + where));
                }
                catch (Exception e)
                {
                    findings.Add(new Finding("obfuscation", Severity.Suspicious, "attribute " + e.GetType().Name + " @ " + where));
                }
            }
        }

        private sealed class ModuleTraits
        {
            public readonly Dictionary<string, MemberRule[]> Rules = new Dictionary<string, MemberRule[]>(StringComparer.Ordinal);
            public string FileUse, FileWrite, AbsolutePath, Climb, RiskyToken, RiskyName, LinkName, FileByName, LaunchTarget, WebUrl, Lookup, Invoke, SystemPlace, SensitiveTarget, TypeEnum, OpenUrl;
            public int Ups;
            public bool Open;
            public readonly List<KeyValuePair<string, bool>> Listed = new List<KeyValuePair<string, bool>>();
            public readonly SortedSet<string> Hosts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            public void Report(List<Finding> findings)
            {
                foreach (var list in Listed)
                {
                    if (Open)
                        TypeEnum = list.Key;
                    if (list.Value)
                        findings.Add(new Finding("reflection-dangerous", Open ? Severity.Dangerous : Severity.Suspicious, "type lookup + invoke @ " + list.Key));
                }
                if (FileUse != null && AbsolutePath != null && !findings.Any(f => f.RuleId == "fs-outside"))
                    findings.Add(new Finding("fs-outside", Severity.Dangerous, AbsolutePath));
                if (FileUse != null && SystemPlace != null && !findings.Any(f => f.RuleId == "fs-outside"))
                    findings.Add(new Finding("fs-outside", Severity.Dangerous, SystemPlace));
                if (FileWrite != null && SensitiveTarget != null && !findings.Any(f => f.RuleId == "fs-write"))
                    findings.Add(new Finding("fs-write", Severity.Dangerous, SensitiveTarget));
                if (FileWrite != null && Ups >= 3)
                    findings.Add(new Finding("fs-outside", Severity.Dangerous, ".. x" + Ups));
                if (TypeEnum != null && Invoke != null && !findings.Any(f => f.RuleId == "reflection-dangerous"))
                    findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, "type lookup + invoke @ " + TypeEnum));
                if (OpenUrl != null && LaunchTarget != null && !findings.Any(f => f.RuleId == "net" && f.Severity == Severity.Dangerous))
                    findings.Add(new Finding("net", Severity.Dangerous, "OpenURL with a file @ " + OpenUrl));
                if (FileWrite != null && Climb != null)
                    findings.Add(new Finding("fs-outside", Severity.Dangerous, Climb));
                if (FileByName != null)
                    findings.Add(new Finding("reflection-dangerous", AbsolutePath != null || Climb != null || LaunchTarget != null ? Severity.Dangerous : Severity.Suspicious, FileByName));
                if (Lookup != null && Invoke != null && LinkName != null)
                    findings.Add(new Finding("net", LaunchTarget != null || WebUrl == null ? Severity.Dangerous : Severity.Suspicious, LinkName));
                if (Lookup != null && RiskyToken != null)
                    findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, RiskyToken));
                if (Lookup != null && Invoke != null && RiskyName != null)
                    findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, RiskyName));
                if (findings.Any(f => f.RuleId == "net"))
                    foreach (string host in Hosts.Take(8))
                        findings.Add(new Finding("host", Severity.Info, host));
            }
        }

        private static MemberRule[] RulesFor(ModuleTraits seen, string typeName, string member, bool ownType)
        {
            string key = (ownType ? "own " : "") + typeName + "::" + member;
            if (!seen.Rules.TryGetValue(key, out var rules))
            {
                IEnumerable<MemberRule> all = ownType ? ScanRules.Members : ScanRules.Members.Concat(ScanRules.GameMembers);
                seen.Rules[key] = rules = all.Where(r => (member != null || r.Members.Length == 0) && r.Matches(typeName, member)).ToArray();
            }
            return rules;
        }

        private static void ScanTypeArguments(object operand, string where, List<Finding> findings, ModuleTraits seen)
        {
            var arguments = new List<TypeReference>();
            if (operand is GenericInstanceMethod gm)
                arguments.AddRange(gm.GenericArguments);
            if ((operand as TypeReference ?? (operand as MemberReference)?.DeclaringType) is GenericInstanceType gt)
                arguments.AddRange(gt.GenericArguments);
            foreach (var argument in arguments)
            {
                string name = argument.GetElementType().FullName;
                foreach (var rule in RulesFor(seen, name, null, argument is TypeDefinition))
                    findings.Add(new Finding(rule.RuleId, rule.Severity, name + " @ " + where));
            }
        }

        private static void ScanMethod(MethodDefinition method, List<Finding> findings, ModuleTraits seen)
        {
            string where = method.DeclaringType.FullName + "." + method.Name;

            if (method.IsPInvokeImpl || method.HasPInvokeInfo)
                findings.Add(new Finding("pinvoke", Severity.Dangerous, (method.PInvokeInfo?.Module?.Name ?? "native") + " @ " + where));

            if (!method.HasBody)
                return;

            bool usesFiles = false;
            bool usesSystemLocation = false;
            bool hasAbsolutePath = false;
            bool usesTypeEnum = false;
            bool usesReflectInvoke = false;
            bool listsAssemblies = false;
            bool asksObjectType = false;
            bool usesOpenUrl = false;
            bool hasWrite = false;
            bool sensitiveWriteTarget = false;
            int ups = 0;
            var literals = new List<string>();
            var byName = new List<Instruction>();

            foreach (var ins in method.Body.Instructions)
            {
                if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string literal)
                {
                    literals.Add(literal);
                    if (ScanRules.IsAbsolutePathLiteral(literal))
                        hasAbsolutePath = true;
                    if (ScanRules.IsSensitiveWriteTarget(literal))
                    {
                        sensitiveWriteTarget = true;
                        seen.SensitiveTarget = literal + " @ " + where;
                    }
                    ups += literal.Split('/', '\\').Count(part => part == "..");
                    if (ScanRules.IsAbsolutePathLiteral(literal))
                        seen.AbsolutePath = where;
                    if (ScanRules.ClimbsOutOfGame(literal))
                        seen.Climb = literal + " @ " + where;
                    if (ScanRules.HiddenCallNames.Contains(literal))
                        findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, literal + " @ " + where));
                    if (ScanRules.RiskyMethodNames.Contains(literal))
                        seen.RiskyName = literal + " @ " + where;
                    if (ScanRules.LinkMethodNames.Contains(literal))
                        seen.LinkName = literal + " @ " + where;
                    if (ScanRules.LooksLikeLaunchTarget(literal))
                        seen.LaunchTarget = where;
                    if (ScanRules.IsWebUrl(literal))
                    {
                        seen.WebUrl = where;
                        if (Uri.TryCreate(literal.Trim(), UriKind.Absolute, out var address) && address.Host.Length > 0)
                            seen.Hosts.Add(address.Host);
                    }
                    continue;
                }

                string typeName;
                string member = null;
                if (ins.Operand is MemberReference mr && mr.DeclaringType != null && !(ins.Operand is TypeReference))
                {
                    typeName = mr.DeclaringType.GetElementType().FullName;
                    member = mr.Name;
                }
                else if (ins.Operand is TypeReference tr)
                {
                    typeName = tr.GetElementType().FullName;
                }
                else
                {
                    continue;
                }

                string key = member == null ? typeName : typeName + "::" + member;
                bool ownType = (ins.Operand as TypeReference ?? ((MemberReference)ins.Operand).DeclaringType) is TypeDefinition;

                foreach (var rule in RulesFor(seen, typeName, member, ownType))
                    findings.Add(new Finding(rule.RuleId, rule.Severity, key + " @ " + where));
                ScanTypeArguments(ins.Operand, where, findings, seen);

                if (member == null && ins.OpCode == OpCodes.Ldtoken && !ownType && ScanRules.RiskyTypeTokens.Contains(typeName))
                    seen.RiskyToken = "typeof " + typeName + " @ " + where;
                if (ScanRules.MethodLookups.Contains(key))
                    seen.Lookup = where;

                if (ScanRules.FileApiTypes.Contains(typeName))
                {
                    usesFiles = true;
                    seen.FileUse = where;
                    if (member != null && ScanRules.FileWriteMembers.Contains(member))
                    {
                        hasWrite = true;
                        seen.FileWrite = where;
                    }
                }
                if (ScanRules.SystemLocationSources.Contains(key))
                {
                    usesSystemLocation = true;
                    seen.SystemPlace = where;
                }
                if (ScanRules.TypeEnumMethods.Contains(key))
                {
                    usesTypeEnum = true;
                    if (member != "GetNestedTypes")
                        seen.TypeEnum = where;
                }
                listsAssemblies |= key == ScanRules.ListAssemblies;
                asksObjectType |= key == "System.Object::GetType";
                seen.Open |= ScanRules.OpensAssembly(typeName, member);
                if (ScanRules.ReflectInvokeMethods.Contains(key))
                {
                    usesReflectInvoke = true;
                    seen.Invoke = where;
                }
                if (!ownType && ScanRules.OpenUrlMethods.Contains(key))
                    usesOpenUrl = true;
                if (member != null && ScanRules.TypeByNameMethods.Contains(key))
                    byName.Add(ins);
            }

            seen.Ups = Math.Max(seen.Ups, ups);
            if (usesFiles && (usesSystemLocation || hasAbsolutePath))
                findings.Add(new Finding("fs-outside", Severity.Dangerous, where));
            else if (hasWrite && sensitiveWriteTarget)
                findings.Add(new Finding("fs-write", Severity.Dangerous, where));

            if (listsAssemblies)
            {
                seen.Listed.Add(new KeyValuePair<string, bool>(where, usesReflectInvoke));
                seen.Open |= asksObjectType;
            }
            if (usesTypeEnum && usesReflectInvoke)
                findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, "type lookup + invoke @ " + where));

            if (usesOpenUrl)
            {
                seen.OpenUrl = where;
                bool safe = literals.Any(ScanRules.IsWebUrl) && literals.All(l => ScanRules.IsWebUrl(l) || !ScanRules.LooksLikeLaunchTarget(l));
                findings.Add(new Finding("net", safe ? Severity.Suspicious : Severity.Dangerous, "OpenURL @ " + where));
            }

            if (byName.Count > 0)
            {
                string named = literals.FirstOrDefault(ScanRules.NamesDangerousType);
                if (named != null)
                    findings.Add(new Finding("reflection-dangerous",
                        named == ScanRules.LoaderType && NeverUsed(method.DeclaringType) ? Severity.Suspicious : Severity.Dangerous, named + " @ " + where));
                else if (literals.Any(l => ScanRules.FileApiTypes.Any(t => l == t || l.StartsWith(t + ",", StringComparison.Ordinal))))
                    seen.FileByName = "file access by name @ " + where;
                if (named == null && byName.Any(i => !HasLiteralArgument(i)))
                    findings.Add(new Finding("reflection-dangerous", Severity.Dangerous, "computed type name @ " + where));
            }
        }

        private static bool NeverUsed(TypeDefinition type)
        {
            if (type.IsNested || !type.IsAbstract || !type.IsSealed || type.Methods.Any(m => m.Name == "Main" || m.Name == "OnLoad" || m.Name == "OnUnload"))
                return false;
            foreach (var other in type.Module.GetTypes())
            {
                bool self = Outer(other) == type;
                foreach (var ins in other.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
                {
                    if (ins.Operand is string text && text.IndexOf(type.Name, StringComparison.Ordinal) >= 0)
                        return false;
                    if (!(ins.Operand is MemberReference used))
                        continue;
                    var owner = used as TypeReference ?? used.DeclaringType;
                    if (owner == null)
                        continue;
                    if (!self && owner.GetElementType() is TypeDefinition target && Outer(target) == type)
                        return false;
                    string called = owner.GetElementType().FullName + "::" + used.Name;
                    if (called == ScanRules.ListAssemblies || ScanRules.TypeEnumMethods.Contains(called))
                        return false;
                }
            }
            return true;
        }

        private static TypeDefinition Outer(TypeDefinition type)
        {
            while (type.DeclaringType != null)
                type = type.DeclaringType;
            return type;
        }

        private static string Where(string detail)
        {
            int at = detail.LastIndexOf(" @ ", StringComparison.Ordinal);
            return at < 0 ? detail : detail.Substring(at + 3);
        }

        private static bool HasLiteralArgument(Instruction call)
        {
            if (call.Operand is MethodReference called && called.Name == "GetType")
            {
                var last = call.Previous;
                while (last != null && (last.OpCode.Code >= Code.Ldc_I4_M1 && last.OpCode.Code <= Code.Ldc_I4))
                    last = last.Previous;
                return last != null && last.OpCode == OpCodes.Ldstr;
            }
            var prev = call.Previous;
            for (int i = 0; i < 3 && prev != null; i++, prev = prev.Previous)
            {
                if (prev.OpCode == OpCodes.Ldstr)
                    return true;
                if (prev.OpCode.FlowControl == FlowControl.Call)
                    return false;
            }
            return false;
        }

        private static void ScanNames(ModuleDefinition module, List<Finding> findings)
        {
            int odd = 0;
            foreach (var type in module.GetTypes())
            {
                if (IsOddName(type.Name))
                    odd++;
                foreach (var method in type.Methods)
                    if (IsOddName(method.Name))
                        odd++;
                foreach (var field in type.Fields)
                    if (IsOddName(field.Name))
                        odd++;
            }
            if (odd >= 3)
                findings.Add(new Finding("obfuscation", Severity.Suspicious, odd + " unreadable names"));
        }

        private static bool IsOddName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return true;
            foreach (char c in name)
            {
                switch (char.GetUnicodeCategory(c))
                {
                    case System.Globalization.UnicodeCategory.Control:
                    case System.Globalization.UnicodeCategory.Format:
                    case System.Globalization.UnicodeCategory.PrivateUse:
                    case System.Globalization.UnicodeCategory.Surrogate:
                    case System.Globalization.UnicodeCategory.OtherNotAssigned:
                    case System.Globalization.UnicodeCategory.SpaceSeparator:
                    case System.Globalization.UnicodeCategory.LineSeparator:
                    case System.Globalization.UnicodeCategory.ParagraphSeparator:
                    case System.Globalization.UnicodeCategory.NonSpacingMark:
                    case System.Globalization.UnicodeCategory.EnclosingMark:
                        return true;
                }
            }
            return false;
        }
    }
}
