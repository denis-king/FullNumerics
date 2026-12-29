using System;
using System.Runtime.InteropServices;

namespace FullNumerics
{
    internal class FullIntCoreFactory
    {
		// FULLINT_FORCE_MANAGED=1 forces the managed fallback core on every platform
		// (used to run the whole test suite against it and compare with the native core).
		public const string ForceManagedEnvVar = "FULLINT_FORCE_MANAGED";

		// The version of the native libraries' exported set this assembly is built with
		// (Fullint64KernelsVersion, Cpu.asm / Cpu.s). Raised together with theirs whenever an entry
		// is added or its arguments change: the test NativeEntries_AsTheVersionSays tells.
		internal const int KernelsVersion = 1;

		public static IFullIntCore Create()
		{
			if (Environment.GetEnvironmentVariable(ForceManagedEnvVar) == "1")
			{
				return new FullIntCoreManaged();
			}

			var os = Environment.OSVersion.Platform;
			var arch = RuntimeInformation.ProcessArchitecture;
			
			if(os == PlatformID.Win32NT)
			{
				if (arch == Architecture.X64)
				{
					return NativeOrManaged(FullIntCoreNative64.Fullint64KernelsVersion, () => new FullIntCoreNative64());
				}
				else if (arch == Architecture.X86)
				{
					return NativeOrManaged(FullIntCoreNative32.Fullint64KernelsVersion, () => new FullIntCoreNative32());
				}
				else if (arch == Architecture.Arm64)
				{
					
				}
			}
			else if (os == PlatformID.Unix)
			{
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
				{
					if (arch == Architecture.X64)
					{
#if NET5_0_OR_GREATER
						// the same x64 kernels (their entries take the System V arguments on Linux,
						// abi.inc): the 64-bit core (NativeLibraryResolver maps its library to the .so)
						return NativeOrManaged(FullIntCoreNative64.Fullint64KernelsVersion, () => new FullIntCoreNative64());
#endif
					}
					else if (arch == Architecture.Arm)
					{
#if NET5_0_OR_GREATER
						// ARMv7 (Sources/arm32, libFullIntOperations_linux_arm.so): the managed core
						// with the ARMv7 kernels where they exist
						return NativeOrManaged(FullIntCoreNativeArm32.Fullint64KernelsVersion, () => new FullIntCoreNativeArm32());
#endif
					}
					else if (arch == Architecture.Arm64)
					{
#if NET5_0_OR_GREATER
						// the AArch64 kernels (Sources/arm64: the x64 entries' names and contracts,
						// libFullIntOperations_linux_arm64.so); no x86 feature bits, so the 64-bit
						// core takes the baseline entries and the division by reciprocal
						return NativeOrManaged(FullIntCoreNative64.Fullint64KernelsVersion, () => new FullIntCoreNative64());
#endif
					}
				}
				else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				{
					if (arch == Architecture.X64)
					{
						
					}
					else if (arch == Architecture.Arm64)
					{
						
					}
				}
			}

			return new FullIntCoreManaged();
		}

		// The native library may be missing or unusable on a given machine (another platform
		// than it was built for, a package without the native asset, a blocked file), or from another
		// version of FullInt, with entries missing or taking other arguments: its version is asked
		// first (before preview.4 the libraries had none: EntryPointNotFoundException). One cheap
		// call proves it loads and runs; if it does not, the managed core is used instead, so
		// the library keeps working everywhere, only slower. Six words: the x86 core adds up to
		// four in managed code, and a one-word probe passed there without the native library.
		internal static IFullIntCore NativeOrManaged(Func<int> kernelsVersion, Func<IFullIntCore> createNative)
		{
			try
			{
				if (kernelsVersion() != KernelsVersion) return new FullIntCoreManaged();
				var core = createNative();
				Span<ulong> a = stackalloc ulong[6], b = stackalloc ulong[6], r = stackalloc ulong[7];
				a[5] = ulong.MaxValue;
				b[5] = 3;
				core.Add(a, b, r);
				if (r[0] == 0 && r[4] == 0 && r[5] == 1 && r[6] == 2)
				{
					return core;
				}
			}
			catch (DllNotFoundException) { }
			catch (EntryPointNotFoundException) { }
			catch (BadImageFormatException) { }
			return new FullIntCoreManaged();
		}
    }
}
