using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace LongOrbit.Client
{
    /// <summary>
    /// Writes every public field of an object graph into one string, by reflection. The smoke run
    /// uses it to prove that a save file read back by JsonUtility is field-for-field the state
    /// that was written, without relying on JsonUtility to check itself.
    /// </summary>
    public static class StateFingerprint
    {
        public static string Of(object value)
        {
            var sb = new StringBuilder();
            Walk(value, sb);
            return sb.ToString();
        }

        private static void Walk(object value, StringBuilder sb)
        {
            if (value == null) { sb.Append("null;"); return; }
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append(';');
                return;
            }
            var list = value as IList;
            if (list != null)
            {
                sb.Append('[');
                foreach (object item in list) Walk(item, sb);
                sb.Append(']');
                return;
            }
            sb.Append(type.Name).Append('{');
            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            Array.Sort(fields, (a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (FieldInfo field in fields)
            {
                sb.Append(field.Name).Append('=');
                Walk(field.GetValue(value), sb);
            }
            sb.Append('}');
        }
    }
}
