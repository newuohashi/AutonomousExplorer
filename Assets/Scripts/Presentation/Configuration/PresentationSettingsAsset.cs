using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace AutonomousExplorer.Presentation.Configuration
{
    /// <summary>Authoring settings only; game rules and Scene instances do not belong here.</summary>
    [CreateAssetMenu(menuName = "AutonomousExplorer/Presentation Settings")]
    public sealed class PresentationSettingsAsset : ScriptableObject
    {
        public CameraSettings Camera = new CameraSettings();
        public PrefabSettings Prefabs = new PrefabSettings();
        public IllustrationBinding[] Illustrations = Array.Empty<IllustrationBinding>();
        public UISettings UI = new UISettings();

        public bool TryGetIllustration(string key, out DirectionalIllustration illustration)
        {
            illustration = null;
            if (string.IsNullOrEmpty(key) || Illustrations == null) return false;
            foreach (var binding in Illustrations)
            {
                if (binding == null || !string.Equals(binding.Key, key, StringComparison.Ordinal)) continue;
                // Ambiguous authoring input must not silently select a different image.
                if (illustration != null || binding.Images == null) { illustration = null; return false; }
                illustration = binding.Images;
            }
            return illustration != null;
        }
    }

    [Serializable]
    public sealed class CameraSettings
    {
        // G3-078's proposed numbers are not approved defaults. Consumers must check this flag.
        public bool IsConfigured;
        public float InitialAzimuthDegrees;
        public float InitialElevationDegrees;
        public float MinimumElevationDegrees;
        public float MaximumElevationDegrees;
        public float InitialOrthographicSize;
        public float MinimumOrthographicSize;
        public float MaximumOrthographicSize;
        public float OrbitDegreesPerPixel;
        public float ZoomSizePerWheelStep;
    }

    [Serializable]
    public sealed class PrefabSettings
    {
        public GameObject Floor;
        public GameObject Wall;
        public GameObject Door;
        public GameObject Container;
        public GameObject Character;
        public GameObject Enemy;
    }

    [Serializable]
    public sealed class IllustrationBinding
    {
        public string Key;
        public DirectionalIllustration Images = new DirectionalIllustration();
    }

    [Serializable]
    public sealed class DirectionalIllustration
    {
        public Texture2D Front;
        public Texture2D Side;
        public Texture2D Back;
    }

    [Serializable]
    public sealed class UISettings
    {
        public PanelSettings PanelSettings;
        public VisualTreeAsset Preparation;
        public VisualTreeAsset Exploration;
        public VisualTreeAsset Result;
        public StyleSheet CommonStyle;
        public UIElementBinding[] Bindings = Array.Empty<UIElementBinding>();

        /// <summary>Resolves a logical role to a UXML name without creating or modifying elements.</summary>
        public bool TryGetElementName(string role, out string elementName)
        {
            elementName = null;
            if (string.IsNullOrEmpty(role) || Bindings == null) return false;
            foreach (var binding in Bindings)
            {
                if (binding == null || !string.Equals(binding.Role, role, StringComparison.Ordinal)) continue;
                if (elementName != null || string.IsNullOrEmpty(binding.ElementName))
                {
                    elementName = null;
                    return false;
                }
                elementName = binding.ElementName;
            }
            return elementName != null;
        }
    }

    [Serializable]
    public sealed class UIElementBinding
    {
        public string Role;
        public string ElementName;
    }
}
