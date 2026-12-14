using System;
using System.Reflection;

namespace EEHOffline
{
    // Shared reflection utilities. EEHOffline.dll deliberately has zero compile-time
    // references to Assembly-CSharp / Zadzen.* (those assemblies aren't available at
    // EEHOffline's build time and NEVER use typeof() against them) -- every cross-assembly
    // type/member is resolved at runtime against the game's live AppDomain.
    public static class Reflect
    {
        // Resolve a type by full name across every assembly loaded in the Unity Mono domain,
        // with a simple-name fallback (guards against a mis-remembered/decompiler-simplified
        // namespace, e.g. Zadzen.Operations.BaseOperation vs Zadzen.Operations.CustomOperations.BaseOperation).
        public static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var t = asm.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { }
            }
            int dot = fullName.LastIndexOf('.');
            string simple = dot >= 0 ? fullName.Substring(dot + 1) : fullName;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch { continue; }
                foreach (var t in types)
                    if (t.Name == simple) return t;
            }
            return null;
        }

        public static Assembly FindAssembly(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return a;
            return null;
        }

        public const BindingFlags AllInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public const BindingFlags AllStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        public const BindingFlags All = AllInstance | AllStatic;

        public static FieldInfo Field(Type t, string name) => t.GetField(name, All);
        public static PropertyInfo Prop(Type t, string name) => t.GetProperty(name, All);

        public static MethodInfo Method(Type t, string name, int argCount = -1)
        {
            foreach (var method in t.GetMethods(All))
                if (method.Name == name && (argCount < 0 || method.GetParameters().Length == argCount))
                    return method;
            return null;
        }

        public static MethodInfo Method(Type t, string name, params Type[] argTypes)
        {
            foreach (var method in t.GetMethods(All))
            {
                if (method.Name != name) continue;
                var ps = method.GetParameters();
                if (ps.Length != argTypes.Length) continue;
                bool matches = true;
                for (int i = 0; i < ps.Length; i++)
                {
                    if (argTypes[i] == null || ps[i].ParameterType == argTypes[i]) continue;
                    matches = false;
                    break;
                }
                if (matches) return method;
            }
            return null;
        }

        public static object GetField(object instance, Type t, string name) => Field(t, name).GetValue(instance);
        public static void SetField(object instance, Type t, string name, object value) => Field(t, name).SetValue(instance, value);
        public static object GetProp(object instance, Type t, string name) => Prop(t, name).GetValue(instance, null);
        public static void SetProp(object instance, Type t, string name, object value) => Prop(t, name).SetValue(instance, value, null);

        // Unwraps CodeStage.AntiCheat.ObscuredTypes.Obscured{Int,Short,Long,Byte,...} -> plain value via op_Implicit.
        public static object Unobscure(object obscured)
        {
            if (obscured == null) return null;
            var t = obscured.GetType();
            var op = t.GetMethod("op_Implicit", new[] { t });
            return op != null ? op.Invoke(null, new[] { obscured }) : obscured;
        }

        public static int UnobscureInt(object obscured) => Convert.ToInt32(Unobscure(obscured));
        public static long UnobscureLong(object obscured) => Convert.ToInt64(Unobscure(obscured));

        // Wraps a plain value into its CodeStage.AntiCheat.ObscuredTypes.Obscured{Int,Short,Long,...}
        // counterpart via that type's own op_Implicit(plainType) -- the reverse of Unobscure().
        // Required before PropertyInfo.SetValue on an Obscured*-typed property/field: reflection
        // does NOT apply C#'s compile-time implicit-operator conversions on its own.
        public static object Obscure(Type obscuredType, object plainValue)
        {
            if (plainValue == null) return null;
            var op = obscuredType.GetMethod("op_Implicit", new[] { plainValue.GetType() });
            if (op == null)
                throw new InvalidOperationException("No op_Implicit(" + plainValue.GetType().Name + ") on " + obscuredType.Name);
            return op.Invoke(null, new[] { plainValue });
        }
    }
}
