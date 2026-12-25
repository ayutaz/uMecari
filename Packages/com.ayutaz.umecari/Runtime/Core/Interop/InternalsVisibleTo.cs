#nullable enable
using System.Runtime.CompilerServices;

// Share scenario token boundaries with the authoring tools without extending the public API.
[assembly: InternalsVisibleTo("UMecari.Editor")]

// Test assemblies (dotnet tests and Unity Test Framework assemblies) may use internal interop helpers.
[assembly: InternalsVisibleTo("UMecari.Core.Tests")]
[assembly: InternalsVisibleTo("UMecari.Tests.Editor")]
[assembly: InternalsVisibleTo("UMecari.Tests.Runtime")]
[assembly: InternalsVisibleTo("UMecari.Runtime")]
