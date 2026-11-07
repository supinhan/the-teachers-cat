# 音频来源与授权

游戏的制作名单要包含下面标了“须署名”的条目。CC0 和公有领域不要求署名，这里照样记下来源，方便查。

## 须署名

- **Oculus Audio Pack**，Meta Platforms, Inc.，CC BY 4.0（https://creativecommons.org/licenses/by/4.0/）
  来源：https://github.com/facebookincubator/Meta-open-sound（`corpora/oculus-audio-pack`）
  用在：`SFX/Cat/SFX_Cat_DoubleJump_0*`（WHSH_WhooshSmall）、`SFX/Cat/SFX_Cat_Dash_0*`（WHSH_WhooshMedium）、`Ambience/AMB_Ch02_Rain`（RAIN_CityRain_LOOP）、`Ambience/AMB_Ch02_RainRoof`（RAINInt_ForestCabinRain_LOOP）

## CC0 / 公有领域

- **Kenney Impact Sounds**，Kenney（kenney.nl），CC0；取自 GitHub 镜像 https://github.com/Boyquotes/kenney-impact-sounds-for-godot
  `SFX/Cat/SFX_Cat_Land_0*`（impact_soft_medium）、`SFX_Cat_WallKick_0*`（impact_wood_light）；`SFX_Cat_Step_Stone_0*`、`SFX_Cat_Step_Wood_0*` 还在但不再使用（猫走路不出声）
- **Kenney RPG Audio**，Kenney，CC0；取自 https://github.com/Boyquotes/kenney-rpg-audio-for-godot
  `SFX/Cat/SFX_Cat_Jump_0*`（cloth）、`SFX/Cutscene/SFX_Door_Slam`（door_close_3）、`SFX_Shutter_Open`（creak_1）、`SFX_Shutter_Close`（door_close_1）、`SFX_Ch01_Footsteps`（footstep 拼成 9 步、约 5 秒）、`SFX_Ch01_Creak`（creak_1 一小段，滤掉高频，约 0.5 秒）
- **Meta Piano**，Meta Platforms, Inc.，CC0；https://github.com/facebookincubator/Meta-open-sound（`systems/instruments/meta-piano`，力度第 3 层，C4–D6）
  `Melody/Piano/`：编辑器里渲染音符旋律、界面音用（原件为 Opus，转成 wav）
- **Electricity Game Sound Pack**，OpenGameArt，CC0；https://opengameart.org/content/electricity-game-sound-pack
  `SFX/Cat/SFX_Cat_Shock_0*`（shieldhit、hit）、`SFX/Storm/SFX_Storm_Warning`（chargestart，现在不用：预警光柱不出声）、`SFX_Storm_Strike_0*` 里的爆裂声（deathboom）
- **Water Splash and sand footsteps**，OpenGameArt，CC0；https://opengameart.org/content/water-splash-and-sand-footsteps
  `SFX/Cat/SFX_Cat_Step_Wet_0*`（splash1、splash2 截短）
- **Rain + Long Thunder**，OpenGameArt，CC0；https://opengameart.org/content/rain-long-thunder
  `SFX/Storm/SFX_Storm_Strike_0*` 的雷声、`SFX_Storm_FarThunder_0*`（截出的雷，远雷滤掉高频）
- **wind1**，Luke.RUSTLTD，OpenGameArt，CC0；https://opengameart.org/content/wind-sound-effects
  `Ambience/AMB_Ch01_Wind`（wind1.wav，滤掉 1.2 kHz 以上、压低音量，首尾交叉成循环）

## Game Jam 主题曲

- `Music/MUS_Theme_Jam.wav`：Game Jam 提供的主题曲录音（Jason Grace 作曲），原样拷贝、未剪辑，作主页背景音乐。规则只许原样用在本次参赛作品里。

## 自己做的

- `Melody/ChNN/*`、`SFX/SFX_NoteDrop`、界面音：按 Game Jam 主题曲（Jason Grace 作曲）扒的音符表 `Melody/ThemeCover.txt` 用上面的钢琴采样渲染，是自己的翻奏，不含官方录音；只能用在这次 Jam 的作品里。

## 占位，发布前要换

- `SFX/Cat/SFX_Cat_Meow_01`：用户给的光厂音效“小猫叫声”（61907），截掉首尾静音、加淡出。光厂素材按其站内授权使用，发布前确认授权范围。

- `Music/MUS_Ch01_Chopin_Tristesse.mp3`、`MUS_Ch01_Debussy_FlaxenHair.mp3`、`MUS_Ch02_Bach_Chaconne.mp3`：用户给的录音，录音版权属于录制方。曲子本身已过版权期，要换成自己录的或 CC0 / 公有领域的录音。
