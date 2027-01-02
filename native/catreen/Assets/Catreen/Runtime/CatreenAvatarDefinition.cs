using UnityEngine;

namespace Catreen.Presentation
{
    [CreateAssetMenu(menuName = "Catreen/Reviewed avatar definition", fileName = "Catreen")]
    public sealed class CatreenAvatarDefinition : ScriptableObject
    {
        [Tooltip("Combined, dressed adult body and head; root at the soles, metres, facing +Z.")]
        public GameObject AvatarPrefab;
        public AnimationClip Idle;
        public AnimationClip Walk;
        public AnimationClip Talk;
        [Tooltip("Path relative to the avatar root. Empty means the root renderer.")]
        public string JawRendererPath = "";
        public string JawBlendShape = "jawOpen";
        public string VisemeA = "viseme_A";
        public string VisemeE = "viseme_E";
        public string VisemeI = "viseme_I";
        public string VisemeO = "viseme_O";
        public string VisemeU = "viseme_U";
        public string BlinkRendererPath = "";
        public string LeftBlinkBlendShape = "eyeBlinkLeft";
        public string RightBlinkBlendShape = "eyeBlinkRight";
        [Tooltip("Set only after reviewing the combined adult avatar, fitted opaque clothing, rig and animation.")]
        public bool AppearanceReviewed;
        [TextArea(3, 8)] public string AppearanceReviewNotes = "";

        public SkinnedMeshRenderer Renderer(Transform root, string path)
        {
            var target = string.IsNullOrEmpty(path) ? root : root.Find(path);
            return target ? target.GetComponent<SkinnedMeshRenderer>() : null;
        }
    }
}