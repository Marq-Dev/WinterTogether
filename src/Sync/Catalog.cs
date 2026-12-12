using System;
using System.Collections.Generic;
using System.Text;

namespace WinterTogether
{
    internal enum Kind : byte { Bool, Int, Float, String }

    internal sealed class Field
    {
        internal readonly string Path, Machine, Name;
        internal readonly Kind Type;
        internal int ListIndex = -1;
        internal int ListCount;
        internal Field(string path, string machine, Kind type, string name)
        {
            Path = path; Machine = machine; Type = type; Name = name;
        }
        public override string ToString()
        {
            return (Path == null ? "Global" : Path + " :: " + Machine) + " / " + Name + " (" + Type + ")";
        }
    }

    internal sealed class Catalog
    {
        private readonly List<Field> fields = new List<Field>();
        private readonly HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        internal int Count { get { return fields.Count; } }
        internal Field this[int index] { get { return fields[index]; } }
        internal uint Schema { get; private set; }

        internal Catalog()
        {
            Schema = 2166136261U;
        }
        internal void Global(Kind type, params string[] variables)
        {
            Local(null, null, type, variables);
        }
        internal void Local(string path, string machine, Kind type, params string[] variables)
        {
            foreach (string name in variables)
                Add(new Field(path, machine, type, name));
        }
        internal void List(string path, string reference, Kind type, int count)
        {
            for (int i = 0; i < count; i++)
                Add(new Field(path, reference, type, "[" + i + "]") { ListIndex = i, ListCount = count });
        }
        private void Add(Field field)
        {
            if (!names.Add(field.Path + "\0" + field.Machine + "\0" + field.Name))
                throw new ArgumentException("Duplicate sync field " + field);
            fields.Add(field);
            // The schema is a compatibility check. Transport identity comes from CoopApi.
            foreach (byte b in Encoding.UTF8.GetBytes(field + "\n"))
                Schema = unchecked((Schema ^ b) * 16777619U);
        }
    }
}
