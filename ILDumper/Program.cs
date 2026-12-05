
using System;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Program
{
    static IEnumerable<TypeDefinition> All(TypeDefinition t){ yield return t; foreach(var n in t.NestedTypes) foreach(var x in All(n)) yield return x; }

    static void Dump(string tag, string path, string typeName, string method)
    {
        var module = ModuleDefinition.ReadModule(path);
        foreach (var top in module.Types)
        foreach (var t in All(top))
        {
            if (t.Name != typeName) continue;
            foreach (var m in t.Methods.Where(x => x.Name == method && x.HasBody))
            {
                var body = m.Body;
                var idx = new Dictionary<Instruction,int>();
                for (int i = 0; i < body.Instructions.Count; i++) idx[body.Instructions[i]] = i;
                Console.WriteLine($"=== [{tag}] {t.FullName}.{method} ({body.Instructions.Count} instrs, maxstack {body.MaxStackSize}) ===");
                foreach (var ins in body.Instructions)
                {
                    var op = ins.Operand?.ToString() ?? "";
                    if (ins.Operand is MethodReference mr) op = mr.Name;
                    if (ins.Operand is FieldReference fr) op = fr.Name;
                    if (ins.Operand is Instruction ti) op = "-> #" + (idx.ContainsKey(ti) ? idx[ti].ToString() : "MISSING!!");
                    if (ins.Operand is Instruction[] arr) op = "switch[" + string.Join(",", arr.Select(a => idx.ContainsKey(a) ? "#"+idx[a] : "MISSING!!")) + "]";
                    Console.WriteLine($"  {idx[ins],3} IL_{ins.Offset:X4} {ins.OpCode,-12} {op}");
                }
                // Exception handlers
                foreach (var h in body.ExceptionHandlers)
                {
                    Func<Instruction,string> r = i => i == null ? "null" : (idx.ContainsKey(i) ? "#"+idx[i] : "MISSING!!");
                    Console.WriteLine($"  EH {h.HandlerType}: try[{r(h.TryStart)}..{r(h.TryEnd)}] handler[{r(h.HandlerStart)}..{r(h.HandlerEnd)}] filter[{r(h.FilterStart)}]");
                }
                // Validation: any branch/switch/handler target missing?
                bool bad = false;
                foreach (var ins in body.Instructions)
                {
                    if (ins.Operand is Instruction ti && !idx.ContainsKey(ti)) { Console.WriteLine($"  !! BRANCH ORPHAN at #{idx[ins]} {ins.OpCode}"); bad = true; }
                    if (ins.Operand is Instruction[] arr) foreach (var a in arr) if (!idx.ContainsKey(a)) { Console.WriteLine($"  !! SWITCH ORPHAN at #{idx[ins]}"); bad = true; }
                }
                foreach (var h in body.ExceptionHandlers)
                    foreach (var bnd in new[]{h.TryStart,h.TryEnd,h.HandlerStart,h.HandlerEnd,h.FilterStart})
                        if (bnd != null && !idx.ContainsKey(bnd)) { Console.WriteLine($"  !! HANDLER ORPHAN ({h.HandlerType})"); bad = true; }
                Console.WriteLine(bad ? "  RESULT: ***ORPHANED TARGETS -> INVALID IL***" : "  RESULT: all targets present");
                Console.WriteLine();
            }
        }
    }

    static void Main()
    {
        string root = @"D:\Downloads\Elements Epic Heroes - Steam Copy\epic_Data\Managed\";
        Dump("ORIG",    root + "Assembly-CSharp.dll.orig", "AccountState", "AddExp");
        Dump("PATCHED", root + "Assembly-CSharp.dll",      "AccountState", "AddExp");
    }
}
