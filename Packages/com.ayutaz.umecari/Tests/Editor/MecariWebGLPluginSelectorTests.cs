#nullable enable
using System;
using System.Reflection;
using NUnit.Framework;

namespace UMecari.Tests.Editor
{
    /// <summary>
    /// <c>MecariWebGLPluginSelector.ShouldInclude</c> keeps exactly the WebGL archive of this
    /// editor's Emscripten line (em3 before Unity 6000.5, em4 from 6000.5) and never excludes
    /// anything else. Pure path logic; the include-in-build delegate itself needs a WebGL build.
    /// The selector is internal to UMecari.Editor, so it is reached through reflection.
    /// </summary>
    public sealed class MecariWebGLPluginSelectorTests
    {
#if UNITY_6000_5_OR_NEWER
        private const string Expected = "em4";
        private const string Other = "em3";
#else
        private const string Expected = "em3";
        private const string Other = "em4";
#endif

        private static Type SelectorType()
        {
            Type? t = Type.GetType("UMecari.Editor.MecariWebGLPluginSelector, UMecari.Editor");
            Assert.That(t, Is.Not.Null, "UMecari.Editor.MecariWebGLPluginSelector not found");
            return t!;
        }

        private static bool ShouldInclude(string assetPath)
        {
            MethodInfo? m = SelectorType().GetMethod("ShouldInclude", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(m, Is.Not.Null, "ShouldInclude(string) not found");
            return (bool)m!.Invoke(null, new object[] { assetPath })!;
        }

        [Test]
        public void ActiveVariant_MatchesEditorLine()
        {
            FieldInfo? f = SelectorType().GetField("ActiveVariant", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(f, Is.Not.Null, "ActiveVariant not found");
            Assert.That(f!.GetRawConstantValue(), Is.EqualTo(Expected));
        }

        [TestCase("Packages/com.ayutaz.umecari/Runtime/Plugins/WebGL/libmecari_capi_webgl_{0}.a")]
        [TestCase("Assets/Plugins/WebGL/libmecari_capi_webgl_{0}.a")]
        public void ArchiveOfThisLine_IsIncluded_OtherLine_IsNot(string pattern)
        {
            Assert.That(ShouldInclude(string.Format(pattern, Expected)), Is.True);
            Assert.That(ShouldInclude(string.Format(pattern, Other)), Is.False);
        }

        [TestCase("Packages/com.ayutaz.umecari/Runtime/Plugins/macOS/libmecari_capi.dylib")]
        [TestCase("Packages/com.ayutaz.umecari/Runtime/Plugins/iOS/libmecari_capi.a")]
        [TestCase("Assets/Plugins/WebGL/libother.a")]
        [TestCase("Assets/Plugins/WebGL/libmecari_capi_webgl_em3.jslib")]
        public void OtherPlugins_AreNeverExcluded(string path)
        {
            Assert.That(ShouldInclude(path), Is.True);
        }
    }
}
