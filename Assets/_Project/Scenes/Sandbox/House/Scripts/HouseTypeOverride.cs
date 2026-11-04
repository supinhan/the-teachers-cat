using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 挂在房屋根节点上，手动指定该栋的类型或换一个种子；立面生成器读取后不再按尺寸与配额自动分配。
    /// </summary>
    public sealed class HouseTypeOverride : MonoBehaviour
    {
        [SerializeField, Tooltip("勾选后使用下面的类型，否则仍按尺寸与配额自动分配")] private bool _useType;
        [SerializeField] private HouseType _type;
        [SerializeField, Tooltip("加到房屋名称种子上的偏移，用于换一种随机结果")] private int _seedOffset;

        public HouseType? Type => _useType ? _type : null;
        public int SeedOffset => _seedOffset;
    }
}
