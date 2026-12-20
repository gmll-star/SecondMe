using System.Reflection;

// Probe copies have distinct executable names so the test can switch between them.
#if !RATE_PROBE
[assembly: AssemblyTitle("SecondMe")]
[assembly: AssemblyProduct("Second Me")]
#endif
[assembly: AssemblyDescription("Windows 操作时间线")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]
[assembly: AssemblyInformationalVersion("0.1.0-beta.1")]
