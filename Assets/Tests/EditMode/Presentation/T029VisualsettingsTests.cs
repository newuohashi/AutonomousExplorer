using AutonomousExplorer.Infrastructure.Definitions;
using AutonomousExplorer.Presentation.Configuration;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AutonomousExplorer.Tests.EditMode.Presentation
{
    [TestFixture, Category("AE.T029")]
    public sealed class T029VisualsettingsTests
    {
        private PresentationSettingsAsset settings;

        [SetUp] public void SetUp() { settings = ScriptableObject.CreateInstance<PresentationSettingsAsset>(); }
        [TearDown] public void TearDown() { Object.DestroyImmediate(settings); }

        [Test]
        public void UnassignedAssetHasNoFallbacksAndCanBeSerialized()
        {
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(settings), settings);
            Assert.That(settings.Camera.IsConfigured, Is.False);
            Assert.That(settings.Prefabs.Floor, Is.Null);
            Assert.That(settings.Prefabs.Character, Is.Null);
            Assert.That(settings.UI.PanelSettings, Is.Null);
            Assert.That(settings.UI.Preparation, Is.Null);
            Assert.That(settings.TryGetIllustration("Engineer", out _), Is.False);
            Assert.That(settings.UI.TryGetElementName("Depart", out _), Is.False);
        }

        [Test]
        public void UnitySerializationPreservesAuthoredCameraAndUxmlMappingWithoutDefaults()
        {
            settings.Camera.IsConfigured = true;
            settings.Camera.MinimumElevationDegrees = 12;
            settings.Camera.MaximumElevationDegrees = 68;
            settings.Camera.OrbitDegreesPerPixel = 0.37f;
            settings.Camera.MinimumOrthographicSize = 2;
            settings.Camera.MaximumOrthographicSize = 24;
            settings.UI.Bindings = new[] { new UIElementBinding { Role = "Depart", ElementName = "customDepart" } };
            var copy = ScriptableObject.CreateInstance<PresentationSettingsAsset>();
            try
            {
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(settings), copy);
                Assert.That(copy.Camera.IsConfigured, Is.True);
                Assert.That(copy.Camera.MinimumElevationDegrees, Is.EqualTo(12));
                Assert.That(copy.Camera.MaximumElevationDegrees, Is.EqualTo(68));
                Assert.That(copy.Camera.OrbitDegreesPerPixel, Is.EqualTo(0.37f));
                Assert.That(copy.Camera.MinimumOrthographicSize, Is.EqualTo(2));
                Assert.That(copy.Camera.MaximumOrthographicSize, Is.EqualTo(24));
                Assert.That(copy.UI.TryGetElementName("Depart", out var name), Is.True);
                Assert.That(name, Is.EqualTo("customDepart"));
                Assert.That(copy.UI.TryGetElementName("depart", out _), Is.False);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void MissingOrAmbiguousBindingsAreSkippedWithoutChangingAuthoringInput()
        {
            settings.UI.Bindings = new[] { null, new UIElementBinding { Role = "Depart", ElementName = "a" },
                new UIElementBinding { Role = "Depart", ElementName = "b" } };
            settings.Illustrations = new[] { null, new IllustrationBinding { Key = "Engineer" },
                new IllustrationBinding { Key = "Engineer" } };
            var before = EditorJsonUtility.ToJson(settings);
            Assert.That(settings.UI.TryGetElementName("Depart", out var name), Is.False);
            Assert.That(name, Is.Null);
            Assert.That(settings.TryGetIllustration("Engineer", out var images), Is.False);
            Assert.That(images, Is.Null);
            Assert.That(EditorJsonUtility.ToJson(settings), Is.EqualTo(before));
            settings.UI.Bindings = null;
            settings.Illustrations = null;
            Assert.That(settings.UI.TryGetElementName(null, out _), Is.False);
            Assert.That(settings.TryGetIllustration("Engineer", out _), Is.False);
        }

        [Test]
        public void UnitySerializationPreservesDirectionalImagesAndToolkitAssetReferences()
        {
            var front = new Texture2D(1, 1);
            var side = new Texture2D(1, 1);
            var back = new Texture2D(1, 1);
            var tree = ScriptableObject.CreateInstance<VisualTreeAsset>();
            var copy = ScriptableObject.CreateInstance<PresentationSettingsAsset>();
            var folder = "Assets/__T029_" + System.Guid.NewGuid().ToString("N");
            try
            {
                AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
                AssetDatabase.CreateAsset(front, folder + "/Front.asset");
                AssetDatabase.CreateAsset(side, folder + "/Side.asset");
                AssetDatabase.CreateAsset(back, folder + "/Back.asset");
                AssetDatabase.CreateAsset(tree, folder + "/Tree.asset");
                settings.Illustrations = new[] { new IllustrationBinding { Key = "Engineer",
                    Images = new DirectionalIllustration { Front = front, Side = side, Back = back } } };
                settings.UI.Preparation = tree;
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(settings), copy);
                Assert.That(copy.TryGetIllustration("Engineer", out var images), Is.True);
                Assert.That(images.Front, Is.EqualTo(front));
                Assert.That(images.Side, Is.EqualTo(side));
                Assert.That(images.Back, Is.EqualTo(back));
                Assert.That(copy.UI.PanelSettings, Is.Null);
                Assert.That(copy.UI.Preparation, Is.EqualTo(tree));
                Assert.That(copy.TryGetIllustration("engineer", out _), Is.False);
                Assert.That(copy.Prefabs.Floor, Is.Null);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(tree);
                Object.DestroyImmediate(front);
                Object.DestroyImmediate(side);
                Object.DestroyImmediate(back);
            }
        }

        [Test]
        public void ChangingPresentationHasNoGameDefinitionDependencyOrMutation()
        {
            var game = ScriptableObject.CreateInstance<GameDefinitionAsset>();
            try
            {
                game.Jobs = new[] { new JobRecord { Id = "Engineer", Stats = new StatsRecord { MaxHP = 100 } } };
                var before = EditorJsonUtility.ToJson(game);
                settings.Camera.IsConfigured = true;
                settings.Camera.OrbitDegreesPerPixel = 5;
                settings.UI.Bindings = new[] { new UIElementBinding { Role = "Depart", ElementName = "changed" } };
                Assert.That(EditorJsonUtility.ToJson(game), Is.EqualTo(before));
                foreach (var reference in typeof(PresentationSettingsAsset).Assembly.GetReferencedAssemblies())
                    Assert.That(reference.Name, Does.Not.StartWith("AutonomousExplorer.Domain").And.Not.StartWith("AutonomousExplorer.Infrastructure"));
            }
            finally { Object.DestroyImmediate(game); }
        }
    }
}
