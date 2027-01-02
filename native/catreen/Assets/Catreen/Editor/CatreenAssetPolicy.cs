using System;
using System.Collections.Generic;
using System.IO;

namespace Catreen.Editor
{
    // Pure source-boundary rule, shared by the Unity validator and offline checks.
    public static class CatreenAssetPolicy
    {
        public const string Root = "Assets/Catreen";
        private static readonly HashSet<string> Scripts = new HashSet<string>(StringComparer.Ordinal)
        {
            Root + "/Runtime/CatreenProtocol.cs",
            Root + "/Runtime/CatreenAvatarDefinition.cs",
            Root + "/Runtime/CatreenBridge.cs"
        };
        private static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.Ordinal)
        {
            ".asset", ".prefab", ".fbx", ".anim", ".mat", ".shader", ".cginc", ".hlsl",
            ".png", ".jpg", ".jpeg", ".tga"
        };

        public static bool Allows(string path, bool directory = false)
        {
            if (path == "Resources/unity_builtin_extra" || path == "Library/unity default resources") return true;
            if (string.IsNullOrEmpty(path) || path.Contains("..") || path.Contains("\\") ||
                path.StartsWith("/", StringComparison.Ordinal)) return false;
            if (path != Root && !path.StartsWith(Root + "/", StringComparison.Ordinal)) return false;
            foreach (string part in path.Split('/'))
                if (string.Equals(part, "Resources", StringComparison.OrdinalIgnoreCase)) return false;
            if (directory) return true;
            if (path == Root + "/Runtime/Catreen.Presentation.asmdef") return true;
            if (Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase)) return Scripts.Contains(path);
            return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        }
    }
}
