using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 游戏图标（美术 11-07 给的像素猫，240×240 按最近邻放大 4 倍存成 Art/UI/T_GameIcon.png，免得缩放时糊掉）设成 Player Settings 的默认图标。
    /// </summary>
    public static class GameIconSetup
    {
        private const string IconPath = "Assets/_Project/Art/UI/T_GameIcon.png";

        [MenuItem("Tools/TeachersCat/Setup Game Icon")]
        public static void Setup()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath) ?? throw new InvalidOperationException("[GameIconSetup] 缺少 " + IconPath);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
            Debug.Log("[GameIconSetup] 默认图标已设为 " + IconPath);
        }
    }
}
