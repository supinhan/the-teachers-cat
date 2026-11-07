# 音频来源与授权

游戏的制作名单要包含下面标了“须署名”的条目。CC0 和公有领域不要求署名，这里照样记下来源，方便查。

## 须署名

- **Oculus Audio Pack**，Meta Platforms, Inc.，CC BY 4.0（https://creativecommons.org/licenses/by/4.0/）
  来源：https://github.com/facebookincubator/Meta-open-sound（`corpora/oculus-audio-pack`）
  用在：`SFX/Cat/SFX_Cat_DoubleJump_0*`（WHSH_WhooshSmall）、`SFX/Cat/SFX_Cat_Dash_0*`（WHSH_WhooshMedium）、`Ambience/AMB_Ch02_Rain`（RAIN_CityRain_LOOP）、`Ambience/AMB_Ch02_RainRoof`（RAINInt_ForestCabinRain_LOOP）

## CC0 / 公有领域

- **Kenney Impact Sounds**，Kenney（kenney.nl），CC0；取自 GitHub 镜像 https://github.com/Boyquotes/kenney-impact-sounds-for-godot
  `SFX/Cat/SFX_Cat_Step_Stone_0*`（footstep_carpet）、`SFX_Cat_Step_Wood_0*`（footstep_wood）、`SFX_Cat_Land_0*`（impact_soft_medium）、`SFX_Cat_WallKick_0*`（impact_wood_light）、`SFX/Cutscene/SFX_Ch01_Wood`（impact_plank_medium）
- **Kenney RPG Audio**，Kenney，CC0；取自 https://github.com/Boyquotes/kenney-rpg-audio-for-godot
  `SFX/Cat/SFX_Cat_Jump_0*`（cloth）、`SFX/Cutscene/SFX_Door_Slam`（door_close_3）、`SFX_Shutter_Open`（creak_1）、`SFX_Shutter_Close`（door_close_1）、`SFX_Ch01_Footsteps`（footstep 拼接）
- **Meta Piano**，Meta Platforms, Inc.，CC0；https://github.com/facebookincubator/Meta-open-sound（`systems/instruments/meta-piano`，力度第 3 层，C4–D6）
  `Melody/Piano/`：编辑器里渲染音符旋律、界面音用（原件为 Opus，转成 wav）
- **Electricity Game Sound Pack**，OpenGameArt，CC0；https://opengameart.org/content/electricity-game-sound-pack
  `SFX/Cat/SFX_Cat_Shock_0*`（shieldhit、hit）、`SFX/Storm/SFX_Storm_Warning`（chargestart）、`SFX_Storm_Strike_0*` 里的爆裂声（deathboom）
- **Water Splash and sand footsteps**，OpenGameArt，CC0；https://opengameart.org/content/water-splash-and-sand-footsteps
  `SFX/Cat/SFX_Cat_Step_Wet_0*`（splash1、splash2 截短）
- **Rain + Long Thunder**，OpenGameArt，CC0；https://opengameart.org/content/rain-long-thunder
  `SFX/Storm/SFX_Storm_Strike_0*` 的雷声、`SFX_Storm_FarThunder_0*`（截出的雷，远雷滤掉高频）
- 维基共享资源（Wikimedia Commons），CC0：
  - Meow of a Siamese cat，freemaster2：https://commons.wikimedia.org/wiki/File:Meow_of_a_Siamese_cat_-_freemaster2.wav → `SFX_Cat_Meow_01`
  - Maullido de gata hembra joven，George Miquilena：https://commons.wikimedia.org/wiki/File:Maullido_de_gata_hembra_joven.ogg → `SFX_Cat_Meow_02`
  - Kcg-nyan (scar)，Danjuma Anthony：https://commons.wikimedia.org/wiki/File:Kcg-nyan_(scar).ogg → `SFX_Cat_Meow_03`
  - Howling wind，Tvabutzku1234：https://commons.wikimedia.org/wiki/File:Howling_wind.ogg → `Ambience/AMB_Ch01_Wind`（首尾交叉成循环）

## 自己做的

- `Melody/ChNN/*`、`SFX/SFX_NoteDrop`、界面音：按 Game Jam 主题曲（Jason Grace 作曲）扒的音符表 `Melody/ThemeCover.txt` 用上面的钢琴采样渲染，是自己的翻奏，不含官方录音；只能用在这次 Jam 的作品里。

## 占位，发布前要换

- `Music/MUS_Ch01_Chopin_Tristesse.mp3`、`MUS_Ch01_Debussy_FlaxenHair.mp3`、`MUS_Ch02_Bach_Chaconne.mp3`：用户给的录音，录音版权属于录制方。曲子本身已过版权期，要换成自己录的或 CC0 / 公有领域的录音。
