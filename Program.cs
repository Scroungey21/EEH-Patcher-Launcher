using Mono.Cecil;
using System;
using System.Linq;

var module = ModuleDefinition.ReadModule("epic_Data/Managed/Assembly-CSharp.dll.orig");
var t = module.GetType("BaseGameManager");
var m = t.Methods.First(x => x.Name == "SendResult");
Console.WriteLine($"Method: {m.Name}, Instructions: {m.Body.Instructions.Count}");
for (int i = 0; i < m.Body.Instructions.Count; i++)
{
    var ins = m.Body.Instructions[i];
    Console.WriteLine($"  IL_{i:X4}: {ins.OpCode} {ins.Operand}");
}
