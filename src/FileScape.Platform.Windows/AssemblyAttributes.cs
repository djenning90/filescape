using System.Runtime.Versioning;

// The whole adapter is Windows-only (PD-4, AD-103): every type in this assembly is marked for the platform analyzer, so
// CA1416 makes every caller outside it guard the call with OperatingSystem.IsWindows(), whatever a type's own
// declaration says (a new helper cannot forget its marker). PlatformBoundaryTests reads this attribute from the built
// assembly's metadata. Preserve: this line; the adapter keeps a cross-platform TFM (it builds and is referenced on Linux).
[assembly: SupportedOSPlatform("windows")]
