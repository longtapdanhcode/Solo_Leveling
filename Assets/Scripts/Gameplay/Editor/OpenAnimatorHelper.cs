using UnityEditor;
using UnityEngine;

namespace MicroArena.Gameplay.Editor
{
    public static class OpenAnimatorHelper
    {
        [MenuItem("Tools/MicroArena/Open Player Animator")]
        public static void OpenPlayerAnimator()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/Player.controller");
            if (ctrl != null)
            {
                Selection.activeObject = ctrl;
                EditorGUIUtility.PingObject(ctrl);
                AssetDatabase.OpenAsset(ctrl);
            }
        }
    }
}
