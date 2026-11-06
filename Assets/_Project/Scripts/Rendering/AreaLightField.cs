using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 一章的盒状面光：每帧挑出镜头附近的盒子写入全局着色参数（HD2D_AreaLights.hlsl），盒子里的表面整面被照亮。
    /// 普通灯同屏数量有上限，这里一块平台只占一个盒子。盒子由场景生成工具写入。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(110)]
    public sealed class AreaLightField : MonoBehaviour
    {
        public const int MaxActive = 64;   // 与 HD2D_MAX_AREA_LIGHTS 一致

        [Serializable]
        public struct Box
        {
            public Vector3 Min, Max;
            [Tooltip("朝上的面的亮度")] public float Top;
            [Tooltip("竖直的面的亮度")] public float Wall;
        }

        [SerializeField] private Box[] _boxes = new Box[0];
        [SerializeField] private Color _color = new(1f, .72f, .42f);
        [SerializeField] private Camera _camera;
        [SerializeField, Min(1), Tooltip("只用镜头左右这么远（米）以内的盒子")] private float _reach = 40;
        [SerializeField, Min(0), Tooltip("朝上的面在盒子后面还能多照这么远（米），墙不会被照到")] private float _topReach;
        [SerializeField, Min(0), Tooltip("平台后面墙上光晕的亮度；0 为没有光晕")] private float _halo;
        [SerializeField, Min(0), Tooltip("竖直的面从盒子顶面往下这么多米渐暗到打底亮度；0 为整面一样亮")] private float _wallFade;
        [SerializeField, Min(0), Tooltip("低处平台下方地面上那片光的亮度；0 为没有")] private float _pool;
        [SerializeField, Tooltip("实时局部光源只照精灵（猫、NPC），环境只受这些盒子照亮")] private bool _lightsSpritesOnly;

        private readonly Vector4[] _min = new Vector4[MaxActive], _max = new Vector4[MaxActive];
        private readonly List<int> _active = new();

        public int Count => _boxes.Length;

        /// <summary>按离 x 的距离从近到远挑出 reach 以内的盒子，最多 limit 个。</summary>
        public static void Select(Box[] boxes, float x, float reach, int limit, List<int> result)
        {
            result.Clear();
            for (int i = 0; i < boxes.Length; i++)
                if (DistanceX(boxes[i], x) <= reach) result.Add(i);
            if (result.Count <= limit) return;
            result.Sort((a, b) => DistanceX(boxes[a], x).CompareTo(DistanceX(boxes[b], x)));
            result.RemoveRange(limit, result.Count - limit);
        }

        private static float DistanceX(in Box box, float x) => Mathf.Max(0, Mathf.Max(box.Min.x - x, x - box.Max.x));

        private void LateUpdate()
        {
            if (!_camera) return;
            Select(_boxes, _camera.transform.position.x, _reach, MaxActive, _active);
            for (int i = 0; i < _active.Count; i++)
            {
                var box = _boxes[_active[i]];
                _min[i] = new Vector4(box.Min.x, box.Min.y, box.Min.z, box.Top);
                _max[i] = new Vector4(box.Max.x, box.Max.y, box.Max.z, box.Wall);
            }
            Shader.SetGlobalVectorArray(ShaderIds.AreaMin, _min);
            Shader.SetGlobalVectorArray(ShaderIds.AreaMax, _max);
            Shader.SetGlobalColor(ShaderIds.AreaColor, _color.linear);
            Shader.SetGlobalFloat(ShaderIds.AreaCount, _active.Count);
            Shader.SetGlobalFloat(ShaderIds.AreaTopReach, _topReach);
            Shader.SetGlobalFloat(ShaderIds.AreaHalo, _halo);
            Shader.SetGlobalFloat(ShaderIds.AreaWallFade, _wallFade);
            Shader.SetGlobalFloat(ShaderIds.AreaPool, _pool);
            Shader.SetGlobalFloat(ShaderIds.LightsSpritesOnly, _lightsSpritesOnly ? 1 : 0);
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(ShaderIds.AreaCount, 0);
            Shader.SetGlobalFloat(ShaderIds.LightsSpritesOnly, 0);
        }
    }
}
