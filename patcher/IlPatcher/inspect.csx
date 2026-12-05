#r "nuget: Mono.Cecil, 0.11.6"
using Mono.Cecil;
using System;
using System.Linq;

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(@"D:\Downloads\Elements Epic Heroes - Steam Copy\epic_Data\Managed");
var readerParams = new ReaderParameters { AssemblyResolver = resolver, ReadWrite = false };
var module = ModuleDefinition.ReadModule(@"D:\Downloads\Elements Epic Heroes - Steam Copy\epic_Data\Managed\Assembly-CSharp.dll.orig", readerParams);

Console.WriteLine("=== Assembly References ===");
foreach (var ar in module.AssemblyReferences)
    Console.WriteLine($"  {ar.Name} v{ar.Version}");

Console.WriteLine("\n=== Looking for UnityEngine in module ===");
var uObj = module.GetType("UnityEngine.Object");
Console.WriteLine($"  UnityEngine.Object exists in module: {uObj != null}");
Console.WriteLine($"  Types starting with 'UnityEngine': {(string.Join(", ", module.Types.Where(t => t.FullName.StartsWith("UnityEngine")).Select(t => t.FullName).Take(10)))}");

Console.WriteLine("\n=== Looking for DontDestroyOnLoad in module ===");
foreach (var t in module.Types)
{
    foreach (var m in t.Methods)
    {
        if (m.Name == "DontDestroyOnLoad")
        {
            Console.WriteLine($"  Found: {t.FullName}.{m.Name}, IsDefinition: {m.IsDefinition}");
        }
    }
}

Console.WriteLine("\n=== Resolving UnityEngine from references ===");
// Try each unity engine reference
foreach (var ar in module.AssemblyReferences.Where(a => a.Name.StartsWith("UnityEngine")))
{
    Console.WriteLine($"\n  Trying: {ar.Name}");
    try
    {
        var asm = module.AssemblyResolver.Resolve(ar);
        if (asm != null)
        {
            Console.WriteLine($"    Resolved OK, modules: {string.Join(", ", asm.Modules.Select(m => m.Name))}");
            var ueObj = asm.MainModule.GetType("UnityEngine.Object");
            Console.WriteLine($"    UnityEngine.Object: {ueObj != null}");
            if (ueObj != null)
            {
                var ddl = ueObj.Methods.FirstOrDefault(m => m.Name == "DontDestroyOnLoad");
                Console.WriteLine($"    DontDestroyOnLoad: {ddl != null}");
                if (ddl != null)
                    Console.WriteLine($"      MethodReference: {ddl}, IsStatic: {ddl.IsStatic}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"    FAILED: {ex.Message}");
    }
}
