using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Core
{
    public static class ModText
    {
        public static string Of(JToken value)
        {
            if (value == null || value.Type == JTokenType.Null || value.Type == JTokenType.Object)
                return null;
            if (value is JArray list)
                return string.Join(", ", list.Select(Of).Where(s => !string.IsNullOrWhiteSpace(s)));
            return value.Type == JTokenType.String ? (string)value : value.ToString();
        }

        public static string[] List(JToken value)
        {
            if (value is JArray list)
                return list.Select(Of).Where(s => s != null).ToArray();
            string one = Of(value);
            return string.IsNullOrWhiteSpace(one) ? new string[0] : new[] { one };
        }

        public static bool On(JToken value) =>
            !string.Equals(Of(value), "false", StringComparison.OrdinalIgnoreCase) && Of(value) != "0";

        public static string Filled(JToken value, string otherwise)
        {
            string text = Of(value);
            return string.IsNullOrWhiteSpace(text) ? otherwise : text;
        }
    }
}
