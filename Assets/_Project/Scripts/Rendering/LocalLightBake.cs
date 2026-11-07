using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 局部光源（点光源、聚光灯）的烘焙结果：按美术像素（1/32 米）烘焙到环境表面的光照图集，设为全局着色参数。
    /// 启用后 HD2D/EnvLit 用图集里的光，不再逐像素计算这些实时光源，实时光源只照猫等精灵（HD2D/SpriteLit）。
    /// 网格第三套 UV 为图集纹素坐标；没有第三套 UV 的网格读到图集左下角的"未烘焙"纹素（透明度 0），仍按实时光源计算。
    /// 图集由编辑器菜单 Tools/TeachersCat/Bake Local Lights 生成（LocalLightBaker），光源或几何改变后须重新烘焙。
    /// 运行时只开着照得到猫与 NPC（_focus 及其 Actors）的实时光源，其余关掉：环境已烘焙，几百盏灯每帧排序分区白白耗时。
    /// 编辑模式下不动灯（烘焙要读它们）。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public sealed class LocalLightBake : MonoBehaviour
    {
        [Tooltip("烘焙图集（RGB 为局部光源的入射光，A 为 1 表示已烘焙）")]
        [SerializeField] private Texture2D _atlas;
        [Tooltip("猫身上的 SeeThroughFocus：运行时只开着照得到猫与它登记的老师、NPC 的实时光源；不指定则不关灯")]
        [SerializeField] private SeeThroughFocus _focus;
        [Tooltip("光源范围外再多留这么远（米）就打开，猫走近时灯已经亮着")]
        [SerializeField, Min(0)] private float _margin = 1f;
        [SerializeField, Tooltip("不算透视目标、但也要照亮的人物（如教堂里的修女，猫进教堂之前她不该让教堂透明）")] private Transform[] _alsoLit = new Transform[0];

        private readonly List<Light> _lights = new();
        private readonly List<Vector3> _targets = new();

        public Texture2D Atlas
        {
            get => _atlas;
            set { _atlas = value; Apply(); }
        }

        private void OnEnable()
        {
            Apply();
            if (!Application.isPlaying || !_focus || !_atlas) return;
            // 场景里所有开着的点光源与聚光灯，之后由这里接管开关
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var l in root.GetComponentsInChildren<Light>(false))
                    if (l.enabled && l.type is LightType.Point or LightType.Spot) _lights.Add(l);
        }

        private void OnValidate() => Apply();

        private void OnDisable()
        {
            Shader.SetGlobalVector(ShaderIds.LocalLightParams, Vector4.zero);
            foreach (var l in _lights) if (l) l.enabled = true;
            _lights.Clear();
        }

        // 猫按物理步移动，LateUpdate 时位置已是本帧的
        private void LateUpdate()
        {
            if (_lights.Count == 0) return;
            _targets.Clear();
            _targets.Add(_focus.transform.position);
            var actors = _focus.Actors;
            for (int i = 0; i < actors.Count; i++)
                if (actors[i] && actors[i].gameObject.activeInHierarchy) _targets.Add(actors[i].position);
            foreach (var extra in _alsoLit)
                if (extra && extra.gameObject.activeInHierarchy) _targets.Add(extra.position);
            foreach (var l in _lights)
            {
                if (!l) continue;
                var p = l.transform.position;
                float reach = l.range + _margin;
                bool on = false;
                for (int i = 0; i < _targets.Count && !on; i++) on = (_targets[i] - p).sqrMagnitude < reach * reach;
                if (l.enabled != on) l.enabled = on;
            }
        }

        private void Apply()
        {
            if (!isActiveAndEnabled) return;
            Shader.SetGlobalTexture(ShaderIds.LocalLightAtlas, _atlas ? _atlas : Texture2D.blackTexture);
            Shader.SetGlobalVector(ShaderIds.LocalLightParams, new Vector4(_atlas ? 1 : 0, 0, 0, 0));
        }
    }
}
