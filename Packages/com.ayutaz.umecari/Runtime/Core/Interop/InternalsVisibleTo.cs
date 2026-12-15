#nullable enable
using System.Runtime.CompilerServices;

// Test assemblies (dotnet tests and Unity Test Framework assemblies) may use internal interop helpers.
[assembly: InternalsVisibleTo("UMecari.Core.Tests")]
[assembly: InternalsVisibleTo("UMecari.Tests.Editor")]
[assembly: InternalsVisibleTo("UMecari.Tests.Runtime")]
[assembly: InternalsVisibleTo("UMecari.Runtime")]
