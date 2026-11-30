using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Copies bounded, named primitive PlayMaker variables with a transition.
    /// Object references and arrays are intentionally omitted because instance IDs
    /// and local Unity references are not portable between game processes.
    /// </summary>
    internal static class PlayMakerVariableCodec
    {
        private const int MaximumBytes = 1024;
        private const int MaximumVariables = 48;
        private const int MaximumNameBytes = 48;
        private const int MaximumStringBytes = 96;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class Entry
        {
            public byte[] Bytes;
        }

        public static byte[] Capture(Component component)
        {
            try
            {
                object fsm = GetMemberValue(component, "Fsm");
                object variables = GetMemberValue(fsm, "Variables");
                if (variables == null) return new byte[0];

                List<Entry> entries = new List<Entry>();
                foreach (object variable in EnumerateVariables(variables))
                {
                    if (variable == null) continue;
                    string name = Convert.ToString(GetMemberValue(variable, "Name"));
                    object value = GetMemberValue(variable, "Value");
                    if (String.IsNullOrEmpty(name) || value == null) continue;

                    byte type = GetTypeCode(value);
                    if (type == 0) continue;
                    byte[] nameBytes;
                    try { nameBytes = Utf8.GetBytes(name); }
                    catch { continue; }
                    if (nameBytes.Length == 0 || nameBytes.Length > MaximumNameBytes) continue;

                    MemoryStream itemStream = new MemoryStream();
                    BinaryWriter item = new BinaryWriter(itemStream);
                    item.Write((byte)nameBytes.Length);
                    item.Write(nameBytes);
                    item.Write(type);
                    if (!WriteValue(item, type, value)) continue;
                    item.Flush();
                    byte[] encoded = itemStream.ToArray();
                    int current = 1;
                    for (int i = 0; i < entries.Count; i++) current += entries[i].Bytes.Length;
                    if (entries.Count >= MaximumVariables || current + encoded.Length > MaximumBytes) continue;
                    Entry entry = new Entry();
                    entry.Bytes = encoded;
                    entries.Add(entry);
                }

                if (entries.Count == 0) return new byte[0];
                MemoryStream output = new MemoryStream();
                BinaryWriter writer = new BinaryWriter(output);
                writer.Write((byte)entries.Count);
                for (int i = 0; i < entries.Count; i++) writer.Write(entries[i].Bytes);
                writer.Flush();
                return output.ToArray();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] PlayMaker variable capture skipped: " + ex.Message);
                return new byte[0];
            }
        }

        public static void Apply(Component component, byte[] bytes)
        {
            if (component == null || bytes == null || bytes.Length == 0) return;
            if (bytes.Length > MaximumBytes) return;
            try
            {
                object fsm = GetMemberValue(component, "Fsm");
                object variables = GetMemberValue(fsm, "Variables");
                if (variables == null) return;

                MemoryStream stream = new MemoryStream(bytes, false);
                BinaryReader reader = new BinaryReader(stream);
                int count = reader.ReadByte();
                if (count > MaximumVariables) return;

                for (int i = 0; i < count; i++)
                {
                    int nameLength = reader.ReadByte();
                    if (nameLength < 1 || nameLength > MaximumNameBytes ||
                        nameLength > stream.Length - stream.Position) return;
                    string name = Utf8.GetString(reader.ReadBytes(nameLength));
                    byte type = reader.ReadByte();
                    object value = ReadValue(reader, type);
                    if (value == null) continue;

                    object target = FindVariable(variables, name, type);
                    if (target != null) SetMemberValue(target, "Value", value);
                }
                if (stream.Position != stream.Length)
                    Debug.LogWarning("[MSC Coop] Ignored trailing PlayMaker variable bytes.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] PlayMaker variable apply skipped: " + ex.Message);
            }
        }

        private static IEnumerable<object> EnumerateVariables(object variables)
        {
            Type type = variables.GetType();
            FieldInfo[] fields = type.GetFields(Flags);
            for (int i = 0; i < fields.Length; i++)
            {
                if (!fields[i].FieldType.IsArray) continue;
                Array values = null;
                try { values = fields[i].GetValue(variables) as Array; } catch { }
                if (values == null) continue;
                for (int j = 0; j < values.Length; j++)
                    if (values.GetValue(j) != null) yield return values.GetValue(j);
            }

            PropertyInfo[] properties = type.GetProperties(Flags);
            for (int i = 0; i < properties.Length; i++)
            {
                if (!properties[i].CanRead || !properties[i].PropertyType.IsArray ||
                    properties[i].GetIndexParameters().Length != 0) continue;
                Array values = null;
                try { values = properties[i].GetValue(variables, null) as Array; } catch { }
                if (values == null) continue;
                for (int j = 0; j < values.Length; j++)
                    if (values.GetValue(j) != null) yield return values.GetValue(j);
            }
        }

        private static object FindVariable(object variables, string name, byte typeCode)
        {
            foreach (object item in EnumerateVariables(variables))
            {
                string candidate = Convert.ToString(GetMemberValue(item, "Name"));
                if (!String.Equals(candidate, name, StringComparison.Ordinal)) continue;
                object value = GetMemberValue(item, "Value");
                if (value != null && GetTypeCode(value) == typeCode) return item;
            }
            return null;
        }

        private static byte GetTypeCode(object value)
        {
            if (value is bool) return 1;
            if (value is int || value is short || value is byte) return 2;
            if (value is float) return 3;
            if (value is string) return 4;
            if (value is Vector2) return 5;
            if (value is Vector3) return 6;
            if (value is Quaternion) return 7;
            if (value is Color) return 8;
            if (value.GetType().IsEnum) return 9;
            return 0;
        }

        private static bool WriteValue(BinaryWriter writer, byte type, object value)
        {
            try
            {
                switch (type)
                {
                    case 1: writer.Write((bool)value); return true;
                    case 2: writer.Write(Convert.ToInt32(value)); return true;
                    case 3: writer.Write(Convert.ToSingle(value)); return true;
                    case 4:
                        byte[] text = Utf8.GetBytes((string)value);
                        if (text.Length > MaximumStringBytes) return false;
                        writer.Write((ushort)text.Length); writer.Write(text); return true;
                    case 5:
                        Vector2 v2 = (Vector2)value; writer.Write(v2.x); writer.Write(v2.y); return true;
                    case 6:
                        Vector3 v3 = (Vector3)value; writer.Write(v3.x); writer.Write(v3.y); writer.Write(v3.z); return true;
                    case 7:
                        Quaternion q = (Quaternion)value; writer.Write(q.x); writer.Write(q.y); writer.Write(q.z); writer.Write(q.w); return true;
                    case 8:
                        Color c = (Color)value; writer.Write(c.r); writer.Write(c.g); writer.Write(c.b); writer.Write(c.a); return true;
                    case 9: writer.Write(Convert.ToInt32(value)); return true;
                }
            }
            catch { }
            return false;
        }

        private static object ReadValue(BinaryReader reader, byte type)
        {
            switch (type)
            {
                case 1: return reader.ReadBoolean();
                case 2: return reader.ReadInt32();
                case 3:
                    float f = reader.ReadSingle();
                    return Single.IsNaN(f) || Single.IsInfinity(f) ? null : (object)f;
                case 4:
                    int length = reader.ReadUInt16();
                    if (length > MaximumStringBytes || length > reader.BaseStream.Length - reader.BaseStream.Position)
                        throw new InvalidDataException("PlayMaker string value length is invalid.");
                    return Utf8.GetString(reader.ReadBytes(length));
                case 5: return new Vector2(reader.ReadSingle(), reader.ReadSingle());
                case 6: return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                case 7: return new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                case 8: return new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                case 9: return reader.ReadInt32();
                default: throw new InvalidDataException("Unknown PlayMaker variable type.");
            }
        }

        private static object GetMemberValue(object target, string name)
        {
            if (target == null) return null;
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, Flags | BindingFlags.DeclaredOnly);
                if (field != null) { try { return field.GetValue(target); } catch { } }
                type = type.BaseType;
            }
            try
            {
                PropertyInfo property = target.GetType().GetProperty(name, Flags);
                if (property != null && property.CanRead && property.GetIndexParameters().Length == 0)
                    return property.GetValue(target, null);
            }
            catch { }
            return null;
        }

        private static void SetMemberValue(object target, string name, object value)
        {
            if (target == null || value == null) return;
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, Flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    try { field.SetValue(target, ConvertForType(value, field.FieldType)); return; } catch { }
                }
                type = type.BaseType;
            }
            try
            {
                PropertyInfo property = target.GetType().GetProperty(name, Flags);
                if (property != null && property.CanWrite)
                    property.SetValue(target, ConvertForType(value, property.PropertyType), null);
            }
            catch { }
        }

        private static object ConvertForType(object value, Type type)
        {
            if (type.IsEnum) return Enum.ToObject(type, Convert.ToInt32(value));
            if (type.IsAssignableFrom(value.GetType())) return value;
            return Convert.ChangeType(value, type);
        }
    }
}