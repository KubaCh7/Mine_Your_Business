using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
namespace CaveTest.Watch
{
    /// Zapisuje bledy kompilacji do Logs/CaveTest/compile.txt, zeby dalo sie je szybko poprawic.
    [InitializeOnLoad]
    public static class CaveWatch
    {
        static CaveWatch()
        {
            string d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/CaveTest"), f = Path.Combine(d, "compile.txt"); Directory.CreateDirectory(d); CompilationPipeline.compilationStarted += o => File.WriteAllText(f, "START\n");
            CompilationPipeline.assemblyCompilationFinished += (a, ms) => { string s = Path.GetFileName(a) + "\n"; foreach (var m in ms) if (m.type == CompilerMessageType.Error || m.file.Contains("CaveTest")) s += m.type + " " + m.message + "\n"; File.AppendAllText(f, s); };
            CompilationPipeline.compilationFinished += o => File.AppendAllText(f, "KONIEC\n");
        }
    }
}
