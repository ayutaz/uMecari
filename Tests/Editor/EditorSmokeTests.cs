using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace UMecari.Tests.Editor
{
    /// <summary>
    /// Cheap editor-side checks: model catalog shape and the presence of the
    /// Tools > uMecari menu items (found via TypeCache, without executing them).
    /// </summary>
    public sealed class EditorSmokeTests
    {
        [Test]
        public void ModelCatalog_HasFiveModels_FourRequired()
        {
            IReadOnlyList<MecariModelSpec> all = MecariModelCatalog.All;

            Assert.That(all.Count, Is.EqualTo(5));
            Assert.That(all.Count(s => s.IsRequired), Is.EqualTo(4));
            Assert.That(MecariModelCatalog.Get(MecariModel.Tenji).IsRequired, Is.False);
            Assert.That(MecariModelCatalog.Release, Is.EqualTo("models-20261212"));

            foreach (MecariModelSpec spec in all)
            {
                Assert.That(spec.FileName, Is.Not.Null.And.Not.Empty, $"{spec.Model}: FileName");
                Assert.That(MecariModelCatalog.Get(spec.Model).Name, Is.EqualTo(spec.Name), $"{spec.Model}: Get() lookup");
            }
        }

        [TestCase("Tools/uMecari/Analyzer")]
        [TestCase("Tools/uMecari/Model Manager")]
        public void MenuItem_IsRegistered(string path)
        {
            HashSet<string> paths = CollectMenuItemPaths();
            Assert.That(paths, Does.Contain(path),
                $"Menu item '{path}' not found. uMecari menu items: {string.Join(", ", paths.Where(p => p.StartsWith("Tools/uMecari")))}");
        }

        /// <summary>
        /// All [MenuItem] paths in the domain, with any trailing shortcut suffix
        /// (e.g. " %#m" or " _F5") removed.
        /// </summary>
        private static HashSet<string> CollectMenuItemPaths()
        {
            var result = new HashSet<string>();
            foreach (MethodInfo method in TypeCache.GetMethodsWithAttribute<MenuItem>())
            {
                foreach (MenuItem attr in method.GetCustomAttributes<MenuItem>(false))
                {
                    if (attr.validate || string.IsNullOrEmpty(attr.menuItem)) continue;
                    result.Add(StripShortcut(attr.menuItem));
                }
            }
            return result;
        }

        private static string StripShortcut(string menuItem)
        {
            int space = menuItem.LastIndexOf(' ');
            if (space < 0 || space == menuItem.Length - 1) return menuItem;
            char c = menuItem[space + 1];
            bool isShortcut = c == '%' || c == '#' || c == '&' || c == '_' || c == '^';
            return isShortcut ? menuItem.Substring(0, space) : menuItem;
        }
    }
}
