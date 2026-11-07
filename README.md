# 《老师的猫》项目说明

HD-2D 横版平台游戏：三维场景、像素精灵角色。角色沿样条玩法路径移动，路径可为直线、斜线或曲线。
Unity 6000.3；URP 17.3（Forward+）；仅启用新 Input System；UI Toolkit。目标平台仅 PC（Windows）。

完整规范见 `Docs/代码架构与规范.md`，设计需求见上级目录 `游戏系统设计_完整版(1).md`。

## 强制规则

- 新代码存放于 `Assets/_Project/Scripts/<模块>/`，命名空间为 `TeachersCat.<模块>`，须遵守 asmdef 依赖方向（Core ← Save ← Progress ← Gameplay / UI / Narrative ← Bootstrap）。
- 规则逻辑（解锁、碎片、台词遮罩、存档合并、路径计算）以纯 C# 实现并配 EditMode 测试；`MonoBehaviour` 仅负责连接。
- 角色水平运动沿 `GameplayPath`（Unity Splines，弧长参数 `s`）进行，路径正方向在屏幕上为向右；不得假定玩法平面为 z = 0。路径切换仅通过 `PathLink`，关卡物件通过 `PathAnchor` 绑定路径。
- 输入仅通过 `InputReader` 访问，不得直接调用 `Keyboard.current`（`Scenes/Sandbox` 试验代码除外）。仅支持键盘与鼠标。
- 正式模块不得引用 `TeachersCat.Sandbox` 程序集；Sandbox 代码须遵守命名规范。
- 不得使用 `GameObject.Find`、`FindObjectOfType` 或额外单例；服务从 `GameServices` 获取。
- 像素：角色 32 PPU，场景默认 32 px/m；贴图 Point 过滤、不压缩、无 Mipmap、NPOT 不缩放；不得以 Transform 缩放调整场景物体尺寸；不提供渲染缩放选项。
- 着色器：名称以 `HD2D/` 开头；核心材质手写 HLSL，兼容 SRP Batcher，包含 ShadowCaster / DepthOnly / DepthNormals 通道；像素采样统一使用 `Includes/HD2D_PixelSampling.hlsl`；全局参数以 `_HD2D_` 为前缀，C# 侧 ID 定义于 `ShaderIds`。
- Renderer Feature 仅使用 RenderGraph API（`RecordRenderGraph`）。
- 存档是单独的 `save.json`（不用 PlayerPrefs），仅在章节通关时写入；音符以 ID 记录，每局音符全部归位、不看存档；设置、键位、语言存储于 `settings.json`，不写入存档。
- 每章音符总数读取 `ChapterNoteTotals`（Setup Menus 数场景写入），不得写死；界面按三位数预留宽度。
- 技能按章节固定：第 N 章可用技能为第 1 至第 N 章 `newSkill` 的并集，进入章节即获得；不读取存档，重玩已通关章节不得使用后续章节的技能。
- 设置页面包含声音、画面、键位、语言四个并列视图，修改即时生效。
- 多语言：简体中文（默认）与英文，使用 Unity Localization；玩家可见文本一律使用字符串表 Key，代码与 UXML 中不得出现中文字面量。

## 编译检查

Unity 编辑器运行期间无法以批处理模式打开工程。可使用 Unity 自带 Roslyn，按 `Assembly-CSharp-Editor.csproj` 中的引用进行离线编译检查：
`D:/unity/Editor/6000.3.25f1/Editor/Data/NetCoreRuntime/dotnet.exe D:/unity/Editor/6000.3.25f1/Editor/Data/DotNetSdkRoslyn/csc.dll @<rsp>`
