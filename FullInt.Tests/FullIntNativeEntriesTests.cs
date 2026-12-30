using System.Reflection;
using System.Runtime.InteropServices;
using FullNumerics;

namespace FullNumerics.Tests
{
    /// <summary>The native libraries' version (FullIntCoreFactory.KernelsVersion) and the entries it stands for.</summary>
    [TestClass]
    public class FullIntNativeEntriesTests
    {
        // a library of another version, or of none, is not used: the managed core instead
        [TestMethod]
        public void AnotherVersion_IsTheManagedCore()
        {
            Func<IFullIntCore> never = () => throw new InvalidOperationException("the core must not be made");
            foreach (int v in new[] { 0, FullIntCoreFactory.KernelsVersion - 1, FullIntCoreFactory.KernelsVersion + 1 })
                Assert.IsInstanceOfType(FullIntCoreFactory.NativeOrManaged(() => v, never), typeof(FullIntCoreManaged));
            Assert.IsInstanceOfType(FullIntCoreFactory.NativeOrManaged(() => throw new EntryPointNotFoundException(), never), typeof(FullIntCoreManaged));
            Assert.IsInstanceOfType(FullIntCoreFactory.NativeOrManaged(() => throw new DllNotFoundException(), never), typeof(FullIntCoreManaged));
        }

#if NET5_0_OR_GREATER
        private const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;

        private static IEnumerable<(string Dll, string Entry, MethodInfo Method)> Imports() =>
            from t in typeof(FullInt).Assembly.GetTypes()
            from m in t.GetMethods(All)
            let a = m.GetCustomAttribute<DllImportAttribute>()
            where a != null && (a.Value == NativeNames.Lib64 || a.Value == NativeNames.Lib32)
            select (a.Value, a.EntryPoint ?? m.Name, m);

        // The entries imported and their arguments, as a hash. When this fails, an import was added,
        // removed or changed: raise KernelsVersion and the number Fullint64KernelsVersion returns in
        // Sources/x64/Cpu.asm, x86/Cpu.asm, arm64/Cpu.s and arm32/Cpu.s, then put the new hash here.
        // (Before a release one raise since the last published version is enough.)
        [TestMethod]
        public void NativeEntries_AsTheVersionSays()
        {
            string P(Type t) => t.IsPointer || t.IsByRef || t == typeof(IntPtr) ? "ptr" : t.Name;
            var lines = Imports().Select(i => $"{i.Dll} {i.Entry}({string.Join(",", i.Method.GetParameters().Select(p => P(p.ParameterType)))}) {P(i.Method.ReturnType)}")
                .Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
            uint h = 2166136261;
            foreach (char c in string.Join("\n", lines)) h = (h ^ c) * 16777619;
            Assert.AreEqual((1, 3130657984u), (FullIntCoreFactory.KernelsVersion, h), string.Join("\n", lines));
        }

        // every entry the running core imports is in the library it runs on
        // (the _recipl divisions are AArch64's alone, the Montgomery product x64's: DivLean, HasNativeMontMul)
        [TestMethod]
        public void NativeEntries_AreExported()
        {
            var core = FullIntCoreFactory.Create().GetType();
            if (core == typeof(FullIntCoreManaged)) Assert.Inconclusive("the managed core");
            string dll = core == typeof(FullIntCoreNative64) ? NativeNames.Lib64 : NativeNames.Lib32;
            var lib = NativeLibrary.Load(NativeLibraryResolver.FileName(dll)!, typeof(FullInt).Assembly, null);
            bool arm64 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
            var missing = Imports().Where(i => i.Method.DeclaringType == core && (arm64 ? !i.Entry.StartsWith("Fullint64MontMul") : !i.Entry.EndsWith("_recipl"))
                && !NativeLibrary.TryGetExport(lib, i.Entry, out _))
                .Select(i => i.Entry).Distinct().ToArray();
            Assert.AreEqual("", string.Join(" ", missing));
        }
#endif
    }
}
