using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    public class LanguageDef
    {
        public string Code { get; set; }
        public string NativeName { get; set; }
        public string EnglishName { get; set; }
        public bool IsComplete { get; set; }

        public LanguageDef(string code, string nativeName)
            : this(code, nativeName, nativeName, false)
        {
        }

        public LanguageDef(string code, string nativeName, string englishName, bool isComplete)
        {
            Code = code;
            NativeName = nativeName;
            EnglishName = englishName;
            IsComplete = isComplete;
        }
    }

    public static class L
    {
        public static readonly LanguageDef[] Languages = new LanguageDef[]
        {
            new LanguageDef("zh-CN", "简体中文",   "Simplified Chinese",  true),
            new LanguageDef("zh-TW", "繁體中文",   "Traditional Chinese", true),
            new LanguageDef("en",    "English",   "English",             true),
            new LanguageDef("ja",    "日本語",     "Japanese",            false),
            new LanguageDef("ko",    "한국어",     "Korean",              false),
            new LanguageDef("es",    "Español",   "Spanish",             false),
            new LanguageDef("fr",    "Français",  "French",              false),
            new LanguageDef("de",    "Deutsch",   "German",              false),
            new LanguageDef("ru",    "Русский",   "Russian",             false),
            new LanguageDef("pt",    "Português", "Portuguese",          false),
            new LanguageDef("it",    "Italiano",  "Italian",             false),
            new LanguageDef("vi",    "Tiếng Việt","Vietnamese",          false)
        };

        private static string _current = "zh-CN";
        private static readonly Dictionary<string, Dictionary<string, string>> _tables = BuildTables();
        private static readonly Dictionary<string, MediaFontFamily> _fontCache = new Dictionary<string, MediaFontFamily>(StringComparer.OrdinalIgnoreCase);

        public static string CurrentLanguage
        {
            get { return _current; }
            set
            {
                if (string.Equals(value, "qps", StringComparison.OrdinalIgnoreCase))
                {
                    _current = "qps";
                    return;
                }
                if (string.IsNullOrEmpty(value) || !_tables.ContainsKey(value))
                {
                    _current = "zh-CN";
                }
                else
                {
                    _current = value;
                }
            }
        }

        public static bool IsPseudoLocale
        {
            get { return string.Equals(_current, "qps", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>
        /// Per-language font fallback stack (Group D6) preventing Japanese/Korean glyphs from rendering with Chinese metrics.
        /// </summary>
        public static MediaFontFamily GetUiFontFamily()
        {
            return GetFontFamilyFor(_current);
        }

        public static MediaFontFamily GetFontFamilyFor(string langCode)
        {
            string code = string.IsNullOrEmpty(langCode) ? "zh-CN" : langCode;
            MediaFontFamily cached;
            if (_fontCache.TryGetValue(code, out cached)) return cached;

            string spec;
            if (code.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || code.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Microsoft JhengHei UI, Microsoft YaHei UI";
            else if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Microsoft YaHei UI";
            else if (code.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Yu Gothic UI, Meiryo UI, Microsoft YaHei UI";
            else if (code.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Malgun Gothic, Microsoft YaHei UI";
            else
                spec = "Segoe UI, Microsoft YaHei UI";

            MediaFontFamily ff = new MediaFontFamily(spec);
            _fontCache[code] = ff;
            return ff;
        }

        public static CultureInfo GetUiCulture()
        {
            try
            {
                if (IsPseudoLocale) return CultureInfo.GetCultureInfo("en-US");
                return CultureInfo.GetCultureInfo(_current);
            }
            catch
            {
                return CultureInfo.InvariantCulture;
            }
        }

        public static string FormatDateTime(DateTime dt)
        {
            return dt.ToString("g", GetUiCulture());
        }

        /// <summary>
        /// Honest translation coverage percentage against the full English master keyset (Group D6).
        /// </summary>
        public static int GetTranslationCoveragePercent(string langCode)
        {
            Dictionary<string, string> enTbl;
            if (!_tables.TryGetValue("en", out enTbl) || enTbl.Count == 0) return 100;
            if (string.Equals(langCode, "en", StringComparison.OrdinalIgnoreCase)
                || string.Equals(langCode, "zh-CN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(langCode, "zh-TW", StringComparison.OrdinalIgnoreCase))
                return 100;
            Dictionary<string, string> cur;
            if (!_tables.TryGetValue(langCode ?? "", out cur) || cur.Count == 0) return 0;
            int translated = 0;
            foreach (KeyValuePair<string, string> kv in enTbl)
            {
                string val;
                if (cur.TryGetValue(kv.Key, out val) && !string.IsNullOrEmpty(val)) translated++;
            }
            int pct = (int)Math.Round(translated * 100.0 / enTbl.Count);
            return Math.Max(1, Math.Min(99, pct));
        }

        /// <summary>
        /// Expands English strings by ~40% wrapped in [...] while preserving {0} format placeholders for overflow testing (qps).
        /// </summary>
        public static string PseudoLocalize(string src)
        {
            if (string.IsNullOrEmpty(src)) return src ?? "";
            int extra = Math.Max(3, (int)Math.Ceiling(src.Length * 0.40));
            StringBuilder pad = new StringBuilder(extra);
            const string glyphs = "ãẽĩõũâêîôû";
            for (int i = 0; i < extra; i++) pad.Append(glyphs[i % glyphs.Length]);
            // Keep format placeholders intact by appending expansion outside them
            return "[" + src + " " + pad.ToString() + "]";
        }

        public static string T(string key)
        {
            Dictionary<string, string> cur;
            string val;
            if (IsPseudoLocale)
            {
                if (_tables.TryGetValue("en", out cur) && cur.TryGetValue(key, out val))
                    return PseudoLocalize(val);
                return PseudoLocalize(key);
            }
            if (_tables.TryGetValue(_current, out cur) && cur.TryGetValue(key, out val))
            {
                return val;
            }
            if (_tables.TryGetValue("en", out cur) && cur.TryGetValue(key, out val))
            {
                return val;
            }
            if (_tables.TryGetValue("zh-CN", out cur) && cur.TryGetValue(key, out val))
            {
                return val;
            }
            return key;
        }

        public static string F(string key, params object[] args)
        {
            try { return string.Format(GetUiCulture(), T(key), args); }
            catch { return T(key); }
        }

        /// <summary>
        /// CLDR-aligned plural selector (.one / .few / .many / .other) supporting Slavic, Romance, Germanic & CJK rules.
        /// </summary>
        public static string GetPluralCategory(string langCode, int n)
        {
            int abs = Math.Abs(n);
            string lc = (langCode ?? "en").ToLowerInvariant();
            if (lc.StartsWith("zh") || lc.StartsWith("ja") || lc.StartsWith("ko") || lc.StartsWith("vi"))
                return "other";
            if (lc.StartsWith("ru") || lc.StartsWith("pl"))
            {
                int m10 = abs % 10;
                int m100 = abs % 100;
                if (m10 == 1 && m100 != 11) return "one";
                if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return "few";
                return "many";
            }
            if (lc.StartsWith("fr") || lc.StartsWith("pt"))
                return (abs == 0 || abs == 1) ? "one" : "other";
            return (abs == 1) ? "one" : "other";
        }

        public static string Plural(string baseKey, int count)
        {
            string cat = GetPluralCategory(_current, count);
            string exactKey = baseKey + "." + cat;
            if (HasKey(exactKey)) return F(exactKey, count);
            string otherKey = baseKey + ".other";
            if (HasKey(otherKey)) return F(otherKey, count);
            return F(baseKey, count);
        }

        public static bool HasKey(string key)
        {
            Dictionary<string, string> cur;
            if (_tables.TryGetValue("en", out cur) && cur.ContainsKey(key)) return true;
            if (_tables.TryGetValue("zh-CN", out cur) && cur.ContainsKey(key)) return true;
            return false;
        }

        private static Dictionary<string, Dictionary<string, string>> BuildTables()
        {
            Dictionary<string, Dictionary<string, string>> all = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            all["zh-CN"] = new Dictionary<string, string>
            {
                {"app_name", "琉璃桌面"},
                {"dock_title", "琉璃桌面 · 应用传送带"},
                {"box_title", "文件收纳箱"},
                {"tray_tip", "琉璃桌面 GlassDesk（右键管理 / 双击置顶查看）"},
                {"balloon_title", "琉璃桌面 GlassDesk 已就绪"},
                {"balloon_text", "顶部应用传送带与右上角 3×3 文件收纳箱已浮现在壁纸上方（右键组件或本图标可随时换色、排序、切语言）。"},
                {"dock_grip_tip", "按住拖动位置（右键可换色、排序、切模式或设置）"},
                {"dock_empty", "将应用快捷方式或程序拖到这里，即可开始使用"},
                {"dock_drop_hint", "+ 松开添加到应用传送带"},
                {"dock_icon_tip", "{0}\n单击打开 · 按住左右拖拽排序 · 右键管理"},
                {"box_header_tip", "按住标题栏可自由拖动位置（右键可锁定或归位）"},
                {"box_empty_1", "把桌面文件或文件夹拖进来"},
                {"box_empty_2", "3×3 宫格收纳 · 滚轮上下翻找"},
                {"box_drop_move", "松开移入收纳箱"},
                {"box_drop_copy", "松开复制到收纳箱"},
                {"box_btn_new_folder", "新建文件夹"},
                {"box_btn_menu", "更多设置与配色"},
                {"box_btn_close", "单独关闭文件收纳箱（可在传送带或托盘重开）"},
                {"box_btn_collapse", "收起侧边栏抽屉"},
                {"box_handle_tip", "点击拉出文件收纳箱（拖文件到边缘也可自动弹开 · 右键设置）"},
                {"box_mode_menu", "收纳箱模式"},
                {"box_mode_card", "桌面卡片模式（3×3 自由拖动）"},
                {"box_mode_sidebar_right", "侧边栏抽屉模式（吸附右侧 · 默认）"},
                {"box_mode_sidebar_left", "侧边栏抽屉模式（吸附左侧）"},

                // Menus - Common
                {"menu_language", "语言 / Language"},
                {"menu_color", "配色色系"},
                {"menu_frost", "磨砂透明度"},
                {"menu_border", "描边样式"},
                {"menu_festival", "节日氛围主题"},
                {"fest_enable", "开启节日氛围系统"},
                {"fest_mode_auto", "自动匹配（按当前时间与地区 · {0}）"},
                {"fest_mode_spring_festival", "春节 · 锦绣灯笼与金箔烟花"},
                {"fest_mode_new_year", "元旦跨年 · 星夜礼花与香槟流光"},
                {"fest_mode_valentine", "情人节 · 玫瑰花瓣与柔光爱心"},
                {"fest_mode_sakura", "樱花季 · 暮春落樱与暖灯微风"},
                {"fest_mode_mid_autumn", "中秋节 · 满月桂影与孔明灯"},
                {"fest_mode_halloween", "万圣节 · 南瓜烛光与幽紫星火"},
                {"fest_mode_christmas", "圣诞节 · 冬夜星灯与飘雪"},
                {"fest_mode_naiwa", "奶蛙趣味 · 雷霆大笑互动（点奶蛙发声）"},
                {"fest_mode_minecraft", "我的世界 · 像素草方块与经验球"},
                {"fest_naiwa_trigger", "⚡ 戳一下奶蛙（随机 8 段原声盲盒）"},
                {"fest_naiwa_pack", "🔊 奶蛙原声音效包（8 段试听）"},
                {"fest_naiwa_tip", "点我随机触发 8 段原声「雷霆奶蛙大笑」⚡"},
                {"fest_name_naiwa", "奶蛙趣味"},
                {"fest_name_minecraft", "我的世界"},
                {"fest_name_spring_festival", "春节"},
                {"fest_name_new_year", "元旦跨年"},
                {"fest_name_valentine", "情人节"},
                {"fest_name_sakura", "樱花季"},
                {"fest_name_mid_autumn", "中秋节"},
                {"fest_name_halloween", "万圣节"},
                {"fest_name_christmas", "圣诞季"},
                {"fest_name_none", "当前无匹配节日"},
                {"fest_note_opacity", "说明：节日主题跟随透明度，不受自定义颜色影响"},
                {"menu_speed", "滚动速度"},
                {"menu_direction", "滚动方向"},
                {"menu_width", "长条宽度"},
                {"menu_corner", "圆角曲率"},
                {"menu_reflection", "水面倒影"},
                {"menu_tray_refl", "传送带水面倒影"},
                {"menu_tray_corner", "传送带圆角曲率"},
                {"menu_scroll_mode", "滚动模式"},
                {"mode_loop", "循环滚动（传送带模式）"},
                {"mode_static", "非循环 · 自由滑动（滚轮左右滚动）"},
                {"mode_paged", "非循环 · 循环换页（按钮 + 滚轮翻页）"},
                {"page_prev_tip", "上一页（循环翻页 · 也支持鼠标滚轮）"},
                {"page_next_tip", "下一页（循环翻页 · 也支持鼠标滚轮）"},
                {"menu_pause", "暂停滚动"},
                {"menu_resume", "继续滚动"},
                {"menu_manage_order", "管理应用顺序..."},
                {"menu_open_item", "打开 {0}"},
                {"menu_restore_one", "还原 {0} 到桌面"},
                {"menu_remove_one", "从传送带移除 {0}"},
                {"menu_speed_slow", "舒缓慢速"},
                {"menu_speed_med", "柔和适中（推荐）"},
                {"menu_speed_fast", "轻快流动"},
                {"menu_speed_turbo", "高速传送"},
                {"menu_dir_left", "向左滚动"},
                {"menu_dir_right", "向右滚动"},
                {"menu_width_s", "紧凑 (580px)"},
                {"menu_width_m", "标准 (820px)"},
                {"menu_width_l", "宽幅 (1040px)"},
                {"menu_width_xl", "超宽 (1280px)"},
                {"corner_0", "直角利落 (0px)"},
                {"corner_4", "精致微圆角 (4px)"},
                {"corner_10", "标准圆角 (10px · 默认)"},
                {"corner_20", "柔和圆润 (20px)"},
                {"corner_32", "大圆角浮岛 (32px)"},
                {"corner_pill", "胶囊全圆角（药丸形）"},
                {"corner_slider", "自定义曲率滑块（实时调节）..."},
                {"refl_enable", "开启水面倒影"},
                {"refl_low", "低画质 · 节能静态（零额外开销）"},
                {"refl_med", "中画质 · 柔波微光（推荐）"},
                {"refl_high", "高画质 · 动态水波纹（极致）"},
                {"pin_desktop", "贴在桌面壁纸上（不遮挡窗口）"},
                {"pin_top", "始终悬浮置顶"},
                {"lock_pos", "锁定位置（防止误拖）"},
                {"add_app", "浏览添加应用..."},
                {"auto_collect", "启动自动收纳 / 退出自动恢复桌面原位"},
                {"import_wizard", "从桌面选择导入快捷方式..."},
                {"restore_all", "还原已隐藏的桌面快捷方式"},
                {"reset_dock_pos", "还原到屏幕顶部居中"},
                {"reset_box_pos", "还原到屏幕右上角"},
                {"open_filebox", "打开文件收纳箱"},
                {"close_filebox", "关闭文件收纳箱"},
                {"close_filebox_hint", "关闭文件收纳箱（可在传送带或托盘重开）"},
                {"hide_dock", "隐藏传送带（可在托盘恢复）"},
                {"startup", "开机自动启动琉璃桌面"},
                {"exit_app", "退出琉璃桌面"},

                // Colors & Frost & Border
                {"preset_lavender", "薰衣草淡紫"},
                {"preset_sunset_orange", "落日暖橙"},
                {"preset_cream_white", "奶油米白"},
                {"preset_sakura_pink", "樱花粉桃"},
                {"preset_ice_blue", "海盐冰蓝"},
                {"preset_mint_green", "薄荷抹茶"},
                {"preset_mist_gray", "琉璃浅灰"},
                {"preset_obsidian_dark", "曜石烟黑"},
                {"custom_color", "自定义实时取色..."},
                {"sync_all", "传送带与文件收纳箱样式同步"},
                {"sync_taskbar", "同时联动 Windows 任务栏（TranslucentTB）"},
                {"frost_ice", "极透轻磨砂（~18%）"},
                {"frost_clear", "清透磨砂（~30% 推荐）"},
                {"frost_soft", "柔和磨砂（~45%）"},
                {"frost_rich", "浓郁雾面（~65%）"},
                {"frost_none", "纯透明无背景（0%）"},
                {"frost_custom_slider", "自定义透明度滑块 (0-100% · 当前 {0}%)..."},
                {"opacity_dlg_title", "自定义玻璃透明度（拖动实时预览）"},
                {"opacity_dlg_label", "整体界面透明度"},
                {"border_normal", "正常描边（柔和玻璃细边）"},
                {"border_custom", "自定义颜色描边（实时取色）..."},
                {"border_feather", "雾化 / 无描边（与背景自然过渡）"},
                {"border_blend_menu", "雾化融入程度"},
                {"blend_30", "轻柔融入（30% · 无硬边微柔化）"},
                {"blend_55", "自然融入（55% · 推荐柔和过渡）"},
                {"blend_80", "深度融入（80% · 轻薄淡雾轮廓）"},
                {"blend_100", "极致无界（100% · 全羽化无缝融背景）"},
                {"blend_custom_slider", "自定义融合度滑块 (0-100% · 当前 {0}%)..."},
                {"feather_dlg_title", "雾化描边融合度（拖动实时预览）"},
                {"feather_dlg_label", "雾化边缘融合程度"},
                {"dock_display_menu", "传送带显示模式"},
                {"dock_mode_normal", "桌面常驻模式"},
                {"dock_mode_drawer", "顶部抽屉模式（靠近顶边拉出）"},
                {"dock_handle_tip", "点击拉出应用传送带（拖应用到顶边也可自动弹开 · 右键设置）"},
                {"dock_btn_collapse", "收起传送带抽屉"},
                {"btn_settings_tip", "打开全部设置中心"},
                {"tray_open_settings", "⚙ 打开全部设置..."},
                {"settings_title", "琉璃桌面 · 全局设置中心"},
                {"settings_nav_appearance", "外观与玻璃"},
                {"settings_nav_dock", "应用传送带"},
                {"settings_nav_box", "文件收纳箱"},
                {"settings_nav_festival", "节日与趣味"},
                {"settings_nav_general", "通用与语言"},
                {"settings_live_badge", "所有修改实时生效并自动保存"},
                {"settings_reset_defaults", "恢复默认配置"},
                {"box_search_placeholder", "搜索文件或文件夹..."},
                {"box_search_empty", "未找到匹配“{0}”的文件"},
                {"box_search_clear_tip", "清除搜索 (Esc)"},
                {"dock_manage_menu", "传送带管理（{0}）"},
                {"dock_new", "＋ 新建传送带..."},
                {"dock_rename", "✎ 重命名此传送带..."},
                {"dock_delete", "🗑 删除此传送带"},
                {"dock_show_name_badge", "显示左上角名称标签"},
                {"dock_use_custom_style", "使用独立自定义样式（不随全局主题）"},
                {"dock_resize_tip", "按住左右拖动可自由调节传送带长度"},
                {"dock_badge_tip", "双击可重命名此传送带"},

                // FileBox Menus
                {"reveal_explorer", "在资源管理器中定位"},
                {"rename", "重命名..."},
                {"move_desktop", "移回桌面"},
                {"recycle", "移至回收站"},
                {"new_folder_menu", "新建文件夹..."},
                {"sweep_desktop", "一键收纳桌面现有文件/文件夹..."},
                {"open_storage_dir", "打开收纳箱真实目录"},
                {"sort_mode", "排序方式"},
                {"sort_folders_recent", "文件夹优先 · 最新在前（默认）"},
                {"sort_recent", "按最新修改时间"},
                {"sort_name", "按名称排序"},
                {"refresh", "刷新列表"},

                // Tray
                {"tray_show_dock", "显示顶部应用传送带"},
                {"tray_show_box", "显示右上角 3×3 文件收纳箱"},
                {"tray_pin_all_desk", "全部贴在壁纸上方（不挡窗口）"},
                {"tray_pin_all_top", "全部悬浮置顶（随时可见）"},
                {"tray_reset_all", "一键归位（顶部居中 + 右上角）"},
                {"tray_open_cfg", "打开软件配置与数据目录"},

                // Dialogs
                {"ok", "确定"},
                {"apply", "确定应用"},
                {"cancel", "取消"},
                {"cancel_restore", "取消还原"},
                {"picker_color_title", "实时磨砂调色盘"},
                {"picker_color_sub", "鼠标划过色盘即可实时预览整个界面变色，点击锁定颜色"},
                {"picker_border_title", "自定义描边颜色"},
                {"picker_border_sub", "鼠标划过色盘即可实时预览边框描边颜色，点击锁定"},
                {"corner_dlg_title", "传送带圆角曲率（拖动实时预览）"},
                {"corner_dlg_label", "圆角曲率半径"},
                {"pill_tag", "胶囊"},
                {"quick_square", "直角"},
                {"quick_micro", "微圆"},
                {"quick_std", "标准"},
                {"quick_round", "圆润"},
                {"quick_pill", "胶囊"},

                // Order manager
                {"order_title", "管理应用顺序"},
                {"order_sub", "拖动列表项或点击右侧按钮调整顺序，修改会实时同步到传送带"},
                {"order_top", "置顶"},
                {"order_up", "上移"},
                {"order_down", "下移"},
                {"order_bottom", "置底"},
                {"order_sort_az", "按名称 A-Z"},
                {"order_remove", "移除"},
                {"order_done", "完成"},

                // First-run wizard
                {"wizard_title", "琉璃桌面 · 选择放入传送带的应用"},
                {"wizard_h1", "欢迎使用琉璃桌面 · 选择应用快捷方式"},
                {"wizard_sub", "默认已全选桌面上的应用快捷方式，你可以取消不需要的项，确认后立即放入顶部传送带。"},
                {"wizard_count", "已选择 {0} / {1} 个桌面应用"},
                {"wizard_sel_all", "全选"},
                {"wizard_desel_all", "取消全选"},
                {"wizard_public", "公共桌面"},
                {"wizard_hide_cb", "验证传送带可正常启动后，自动从桌面隐藏已选中的快捷方式"},
                {"wizard_hide_note", "安全保障：先完整复制并校验目标程序有效再隐藏桌面原图标；退出或右键可自动还原回原位。"},
                {"wizard_skip", "暂不导入"},
                {"wizard_confirm_n", "确认导入 ({0})"},
                {"wizard_confirm_0", "不导入并启动"}
            };

            all["zh-TW"] = new Dictionary<string, string>
            {
                {"app_name", "琉璃桌面"},
                {"dock_title", "琉璃桌面 · 應用傳送帶"},
                {"box_title", "檔案收納箱"},
                {"tray_tip", "琉璃桌面 GlassDesk（右鍵管理 / 雙擊置頂查看）"},
                {"balloon_title", "琉璃桌面 GlassDesk 已就緒"},
                {"balloon_text", "頂部應用傳送帶與右上角 3×3 檔案收納箱已浮現於桌布上方（右鍵元件或本圖示可隨時換色、排序與切換語言）。"},
                {"dock_grip_tip", "按住拖曳位置（右鍵可換色、排序、切換模式或設定）"},
                {"dock_empty", "將應用捷徑或程式拖曳到這裡即可開始使用"},
                {"dock_drop_hint", "+ 放開以加入應用傳送帶"},
                {"dock_icon_tip", "{0}\n單擊開啟 · 按住左右拖曳排序 · 右鍵管理"},
                {"box_header_tip", "按住標題列可自由拖曳位置（右鍵可鎖定或歸位）"},
                {"box_empty_1", "把桌面檔案或資料夾拖進來"},
                {"box_empty_2", "3×3 宮格收納 · 滾輪上下翻找"},
                {"box_drop_move", "放開移入收納箱"},
                {"box_drop_copy", "放開複製到收納箱"},
                {"box_btn_new_folder", "新增資料夾"},
                {"box_btn_menu", "更多設定與配色"},
                {"box_btn_close", "單獨關閉檔案收納箱（可在傳送帶或系統匣重開）"},
                {"box_btn_collapse", "收起側邊欄抽屜"},
                {"box_handle_tip", "點擊拉出檔案收納箱（拖檔案到邊緣也可自動彈開 · 右鍵設定）"},
                {"box_mode_menu", "收納箱模式"},
                {"box_mode_card", "桌面卡片模式（3×3 自由拖動）"},
                {"box_mode_sidebar_right", "側邊欄抽屜模式（吸附右側 · 預設）"},
                {"box_mode_sidebar_left", "側邊欄抽屜模式（吸附左側）"},
                {"menu_language", "語言 / Language"},
                {"menu_color", "配色色系"},
                {"menu_frost", "霧面透明度"},
                {"menu_border", "描邊樣式"},
                {"menu_festival", "節日氛圍主題"},
                {"fest_enable", "開啟節日氛圍系統"},
                {"fest_mode_auto", "自動匹配（依當前時間與地區 · {0}）"},
                {"fest_mode_spring_festival", "春節 · 錦繡燈籠與金箔煙火"},
                {"fest_mode_new_year", "元旦跨年 · 星夜煙火與香檳流光"},
                {"fest_mode_valentine", "情人節 · 玫瑰花瓣與柔光愛心"},
                {"fest_mode_sakura", "櫻花季 · 暮春落櫻與暖燈微風"},
                {"fest_mode_mid_autumn", "中秋節 · 滿月桂影與天燈"},
                {"fest_mode_halloween", "萬聖節 · 南瓜燭光與幽紫星火"},
                {"fest_mode_christmas", "聖誕節 · 冬夜星燈與飄雪"},
                {"fest_mode_naiwa", "奶蛙趣味 · 雷霆大笑互動（點奶蛙發聲）"},
                {"fest_mode_minecraft", "我的世界 · 像素草方塊與經驗球"},
                {"fest_naiwa_trigger", "⚡ 戳一下奶蛙（隨機 8 段原聲盲盒）"},
                {"fest_naiwa_pack", "🔊 奶蛙原聲音效包（8 段試聽）"},
                {"fest_naiwa_tip", "點我隨機觸發 8 段原聲「雷霆奶蛙大笑」⚡"},
                {"fest_name_naiwa", "奶蛙趣味"},
                {"fest_name_minecraft", "我的世界"},
                {"fest_name_spring_festival", "春節"},
                {"fest_name_new_year", "元旦跨年"},
                {"fest_name_valentine", "情人節"},
                {"fest_name_sakura", "櫻花季"},
                {"fest_name_mid_autumn", "中秋節"},
                {"fest_name_halloween", "萬聖節"},
                {"fest_name_christmas", "聖誕季"},
                {"fest_name_none", "目前無匹配節日"},
                {"fest_note_opacity", "說明：節日主題跟隨透明度，不受自訂顏色影響"},
                {"menu_speed", "滾動速度"},
                {"menu_direction", "滾動方向"},
                {"menu_width", "長條寬度"},
                {"menu_corner", "圓角曲率"},
                {"menu_reflection", "水面鏡像倒影"},
                {"menu_tray_refl", "傳送帶水面倒影"},
                {"menu_tray_corner", "傳送帶圓角曲率"},
                {"menu_scroll_mode", "滾動模式"},
                {"mode_loop", "循環滾動（傳送帶模式）"},
                {"mode_static", "非循環 · 自由滑動（滾輪左右滾動）"},
                {"mode_paged", "非循環 · 循環換頁（按鈕 + 滾輪翻頁）"},
                {"page_prev_tip", "上一頁（循環翻頁 · 也支援滑鼠滾輪）"},
                {"page_next_tip", "下一頁（循環翻頁 · 也支援滑鼠滾輪）"},
                {"menu_pause", "暫停滾動"},
                {"menu_resume", "繼續滾動"},
                {"menu_manage_order", "管理應用順序..."},
                {"menu_open_item", "開啟 {0}"},
                {"menu_restore_one", "還原 {0} 到桌面"},
                {"menu_remove_one", "從傳送帶移除 {0}"},
                {"menu_speed_slow", "舒緩慢速"},
                {"menu_speed_med", "柔和適中（推薦）"},
                {"menu_speed_fast", "輕快流動"},
                {"menu_speed_turbo", "高速傳送"},
                {"menu_dir_left", "向左滾動"},
                {"menu_dir_right", "向右滾動"},
                {"menu_width_s", "精巧 (580px)"},
                {"menu_width_m", "標準 (820px)"},
                {"menu_width_l", "寬幅 (1040px)"},
                {"menu_width_xl", "超寬 (1280px)"},
                {"corner_0", "直角俐落 (0px)"},
                {"corner_4", "精緻微圓角 (4px)"},
                {"corner_10", "標準圓角 (10px · 預設)"},
                {"corner_20", "柔和圓潤 (20px)"},
                {"corner_32", "大圓角浮島 (32px)"},
                {"corner_pill", "膠囊全圓角（藥丸形）"},
                {"corner_slider", "自訂曲率滑桿（即時調整）..."},
                {"refl_enable", "開啟水面倒影"},
                {"refl_low", "低畫質 · 節能靜態"},
                {"refl_med", "中畫質 · 柔波微光（推薦）"},
                {"refl_high", "高畫質 · 動態水波紋（極致）"},
                {"pin_desktop", "貼在桌面桌布上（不遮擋視窗）"},
                {"pin_top", "永遠懸浮置頂"},
                {"lock_pos", "鎖定位置（防止誤拖）"},
                {"add_app", "瀏覽新增應用..."},
                {"auto_collect", "啟動自動收納 / 結束自動還原桌面原位"},
                {"import_wizard", "從桌面選擇匯入捷徑..."},
                {"restore_all", "還原已隱藏的桌面捷徑"},
                {"reset_dock_pos", "還原至螢幕頂部置中"},
                {"reset_box_pos", "還原至螢幕右上角"},
                {"open_filebox", "開啟檔案收納箱"},
                {"close_filebox", "關閉檔案收納箱"},
                {"close_filebox_hint", "關閉檔案收納箱（可在傳送帶或系統匣重開）"},
                {"hide_dock", "隱藏傳送帶（可在系統匣恢復）"},
                {"startup", "開機自動啟動琉璃桌面"},
                {"exit_app", "結束琉璃桌面"},
                {"preset_lavender", "薰衣草淡紫"},
                {"preset_sunset_orange", "落日暖橙"},
                {"preset_cream_white", "奶油米白"},
                {"preset_sakura_pink", "櫻花粉桃"},
                {"preset_ice_blue", "海鹽冰藍"},
                {"preset_mint_green", "薄荷抹茶"},
                {"preset_mist_gray", "琉璃淺灰"},
                {"preset_obsidian_dark", "曜石煙黑"},
                {"custom_color", "自訂即時取色..."},
                {"sync_all", "傳送帶與檔案收納箱樣式同步"},
                {"sync_taskbar", "同時聯動 Windows 工作列（TranslucentTB）"},
                {"frost_ice", "極透輕霧面（~18%）"},
                {"frost_clear", "清透霧面（~30% 推薦）"},
                {"frost_soft", "柔和霧面（~45%）"},
                {"frost_rich", "濃郁霧面（~65%）"},
                {"frost_none", "純透明無背景（0%）"},
                {"frost_custom_slider", "自訂透明度滑桿 (0-100% · 目前 {0}%)..."},
                {"opacity_dlg_title", "自訂玻璃透明度（拖動即時預覽）"},
                {"opacity_dlg_label", "整體介面透明度"},
                {"border_normal", "正常描邊（柔和玻璃細邊）"},
                {"border_custom", "自訂顏色描邊（即時取色）..."},
                {"border_feather", "霧化 / 無描邊（與背景自然過渡）"},
                {"border_blend_menu", "霧化融入程度"},
                {"blend_30", "輕柔融入（30%）"},
                {"blend_55", "自然融入（55% 推薦）"},
                {"blend_80", "深度融入（80%）"},
                {"blend_100", "極致無界（100%）"},
                {"blend_custom_slider", "自訂融合度滑桿 (0-100% · 目前 {0}%)..."},
                {"feather_dlg_title", "霧化描邊融合度（拖動即時預覽）"},
                {"feather_dlg_label", "霧化邊緣融合程度"},
                {"dock_display_menu", "傳送帶顯示模式"},
                {"dock_mode_normal", "桌面常駐模式"},
                {"dock_mode_drawer", "頂部抽屜模式（靠近頂邊拉出）"},
                {"dock_handle_tip", "點擊拉出應用傳送帶（拖應用到頂邊也可自動彈開 · 右鍵設定）"},
                {"dock_btn_collapse", "收起傳送帶抽屜"},
                {"btn_settings_tip", "開啟全部設定中心"},
                {"tray_open_settings", "⚙ 開啟全部設定..."},
                {"settings_title", "琉璃桌面 · 全域設定中心"},
                {"settings_nav_appearance", "外觀與玻璃"},
                {"settings_nav_dock", "應用傳送帶"},
                {"settings_nav_box", "檔案收納箱"},
                {"settings_nav_festival", "節日與趣味"},
                {"settings_nav_general", "一般與語言"},
                {"settings_live_badge", "所有修改即時生效並自動儲存"},
                {"settings_reset_defaults", "還原預設設定"},
                {"box_search_placeholder", "搜尋檔案或資料夾..."},
                {"box_search_empty", "找不到符合「{0}」的檔案"},
                {"box_search_clear_tip", "清除搜尋 (Esc)"},
                {"dock_manage_menu", "傳送帶管理（{0}）"},
                {"dock_new", "＋ 新增傳送帶..."},
                {"dock_rename", "✎ 重新命名此傳送帶..."},
                {"dock_delete", "🗑 刪除此傳送帶"},
                {"dock_show_name_badge", "顯示左上角名稱標籤"},
                {"dock_use_custom_style", "使用獨立自訂樣式（不隨全域主題）"},
                {"dock_resize_tip", "按住左右拖動可自由調整傳送帶長度"},
                {"dock_badge_tip", "雙擊可重新命名此傳送帶"},
                {"reveal_explorer", "在檔案總管中顯示"},
                {"rename", "重新命名..."},
                {"move_desktop", "移回桌面"},
                {"recycle", "移至資源回收筒"},
                {"new_folder_menu", "新增資料夾..."},
                {"sweep_desktop", "一鍵收納桌面現有檔案/資料夾..."},
                {"open_storage_dir", "開啟收納箱真實目錄"},
                {"sort_mode", "排序方式"},
                {"sort_folders_recent", "資料夾優先 · 最新在前"},
                {"sort_recent", "依最新修改時間"},
                {"sort_name", "依名稱排序"},
                {"refresh", "重新整理列表"},
                {"tray_show_dock", "顯示頂部應用傳送帶"},
                {"tray_show_box", "顯示右上角 3×3 檔案收納箱"},
                {"tray_pin_all_desk", "全部貼於桌布上方（不擋視窗）"},
                {"tray_pin_all_top", "全部懸浮置頂（隨時可見）"},
                {"tray_reset_all", "一鍵歸位（頂部置中 + 右上角）"},
                {"tray_open_cfg", "開啟軟體設定與資料目錄"},
                {"ok", "確定"},
                {"apply", "確定套用"},
                {"cancel", "取消"},
                {"cancel_restore", "取消還原"},
                {"picker_color_title", "即時霧面調色盤"},
                {"picker_color_sub", "滑鼠滑過色盤即可即時預覽整個介面變色，點擊鎖定顏色"},
                {"picker_border_title", "自訂描邊顏色"},
                {"picker_border_sub", "滑鼠滑過色盤即可即時預覽邊框描邊顏色，點擊鎖定"},
                {"corner_dlg_title", "傳送帶圓角曲率（拖曳即時預覽）"},
                {"corner_dlg_label", "圓角曲率半徑"},
                {"pill_tag", "膠囊"},
                {"quick_square", "直角"},
                {"quick_micro", "微圓"},
                {"quick_std", "標準"},
                {"quick_round", "圓潤"},
                {"quick_pill", "膠囊"},
                {"order_title", "管理應用順序"},
                {"order_sub", "拖曳項目或點擊右側按鈕調整順序，變更將即時同步至傳送帶"},
                {"order_top", "置頂"},
                {"order_up", "上移"},
                {"order_down", "下移"},
                {"order_bottom", "置底"},
                {"order_sort_az", "依名稱 A-Z"},
                {"order_remove", "移除"},
                {"order_done", "完成"},
                {"wizard_title", "琉璃桌面 · 選擇放入傳送帶的應用"},
                {"wizard_h1", "歡迎使用琉璃桌面 · 選擇應用捷徑"},
                {"wizard_sub", "預設已全選桌面應用捷徑，您可取消不需要的項目，確認後立即放入傳送帶。"},
                {"wizard_count", "已選擇 {0} / {1} 個桌面應用"},
                {"wizard_sel_all", "全選"},
                {"wizard_desel_all", "取消全選"},
                {"wizard_public", "公用桌面"},
                {"wizard_hide_cb", "驗證傳送帶可正常啟動後，自動從桌面隱藏已選捷徑"},
                {"wizard_hide_note", "安全保障：先完整複製並驗證有效再隱藏桌面原圖示；結束或右鍵可自動還原回原位。"},
                {"wizard_skip", "暫不匯入"},
                {"wizard_confirm_n", "確認匯入 ({0})"},
                {"wizard_confirm_0", "不匯入並啟動"}
            };

            all["en"] = new Dictionary<string, string>
            {
                {"app_name", "GlassDesk"},
                {"dock_title", "GlassDesk · App Conveyor"},
                {"box_title", "File Box"},
                {"tray_tip", "GlassDesk (Right-click for menu / Double-click to show)"},
                {"balloon_title", "GlassDesk is Ready"},
                {"balloon_text", "App Conveyor & 3×3 File Box are now floating above your wallpaper. Right-click to customize colors, order & language."},
                {"dock_grip_tip", "Drag to move (Right-click to customize)"},
                {"dock_empty", "Drop app shortcuts or executables here to get started"},
                {"dock_drop_hint", "+ Drop to add to Conveyor"},
                {"dock_icon_tip", "{0}\nClick to launch · Drag horizontally to reorder · Right-click for menu"},
                {"box_header_tip", "Drag title bar to move (Right-click to lock or reset)"},
                {"box_empty_1", "Drop desktop files or folders here"},
                {"box_empty_2", "3×3 Grid Box · Scroll with mouse wheel"},
                {"box_drop_move", "Drop to move into File Box"},
                {"box_drop_copy", "Drop to copy into File Box"},
                {"box_btn_new_folder", "New Folder"},
                {"box_btn_menu", "Settings & Theme"},
                {"box_btn_close", "Close File Box (reopen from Conveyor or Tray)"},
                {"box_btn_collapse", "Collapse Sidebar Drawer"},
                {"box_handle_tip", "Click to open File Box drawer (drag files to edge to auto-open · Right-click for options)"},
                {"box_mode_menu", "File Box Mode"},
                {"box_mode_card", "Desktop Card Mode (3×3 Draggable)"},
                {"box_mode_sidebar_right", "Sidebar Drawer (Right Edge · Default)"},
                {"box_mode_sidebar_left", "Sidebar Drawer (Left Edge)"},
                {"menu_language", "Language"},
                {"menu_color", "Color Theme"},
                {"menu_frost", "Frost Opacity"},
                {"menu_border", "Border Style"},
                {"menu_festival", "Festival Themes"},
                {"fest_enable", "Enable Festival Atmosphere"},
                {"fest_mode_auto", "Auto by Date & Region ({0})"},
                {"fest_mode_spring_festival", "Lunar New Year · Red Lanterns & Gold Foil"},
                {"fest_mode_new_year", "New Year · Midnight Fireworks & Champagne"},
                {"fest_mode_valentine", "Valentine's Day · Rose Petals & Soft Hearts"},
                {"fest_mode_sakura", "Sakura Season · Drifting Cherry Blossoms"},
                {"fest_mode_mid_autumn", "Mid-Autumn · Full Moon & Sky Lanterns"},
                {"fest_mode_halloween", "Halloween · Pumpkin Glow & Mystic Wisps"},
                {"fest_mode_christmas", "Christmas · Fairy Lights & Snowfall"},
                {"fest_mode_naiwa", "Naiwa Meme · Interactive Thunder Laugh"},
                {"fest_mode_minecraft", "Minecraft · Pixel Grass, Torches & XP Orbs"},
                {"fest_naiwa_trigger", "Trigger Random Naiwa Laugh (8 Original Clips)"},
                {"fest_naiwa_pack", "Naiwa Original Sound Pack (8 Clips)"},
                {"fest_naiwa_tip", "Click me for random original Naiwa Thunder Laugh (8 clips)!"},
                {"fest_name_naiwa", "Naiwa Fun"},
                {"fest_name_minecraft", "Minecraft"},
                {"fest_name_spring_festival", "Lunar New Year"},
                {"fest_name_new_year", "New Year"},
                {"fest_name_valentine", "Valentine's Day"},
                {"fest_name_sakura", "Sakura Season"},
                {"fest_name_mid_autumn", "Mid-Autumn"},
                {"fest_name_halloween", "Halloween"},
                {"fest_name_christmas", "Christmas Season"},
                {"fest_name_none", "No Active Holiday Today"},
                {"fest_note_opacity", "Follows glass opacity · Independent of color preset"},
                {"menu_speed", "Scroll Speed"},
                {"menu_direction", "Scroll Direction"},
                {"menu_width", "Bar Width"},
                {"menu_corner", "Corner Radius"},
                {"menu_reflection", "Water Reflection"},
                {"menu_tray_refl", "Conveyor Reflection"},
                {"menu_tray_corner", "Conveyor Corner Radius"},
                {"menu_scroll_mode", "Scroll Mode"},
                {"mode_loop", "Looping Conveyor (Auto-Scroll)"},
                {"mode_static", "Non-Looping · Free Wheel Scroll"},
                {"mode_paged", "Non-Looping · Cyclic Pages (Buttons + Wheel)"},
                {"page_prev_tip", "Previous Page (Cyclic · Mouse Wheel supported)"},
                {"page_next_tip", "Next Page (Cyclic · Mouse Wheel supported)"},
                {"menu_pause", "Pause Scrolling"},
                {"menu_resume", "Resume Scrolling"},
                {"menu_manage_order", "Manage App Order..."},
                {"menu_open_item", "Open {0}"},
                {"menu_restore_one", "Restore {0} to Desktop"},
                {"menu_remove_one", "Remove {0} from Conveyor"},
                {"menu_speed_slow", "Slow & Calm"},
                {"menu_speed_med", "Balanced (Recommended)"},
                {"menu_speed_fast", "Brisk"},
                {"menu_speed_turbo", "Turbo"},
                {"menu_dir_left", "Scroll Left"},
                {"menu_dir_right", "Scroll Right"},
                {"menu_width_s", "Compact (580px)"},
                {"menu_width_m", "Standard (820px)"},
                {"menu_width_l", "Wide (1040px)"},
                {"menu_width_xl", "Ultra-Wide (1280px)"},
                {"corner_0", "Sharp (0px)"},
                {"corner_4", "Subtle (4px)"},
                {"corner_10", "Standard (10px · Default)"},
                {"corner_20", "Smooth (20px)"},
                {"corner_32", "Floating Island (32px)"},
                {"corner_pill", "Full Capsule (Pill)"},
                {"corner_slider", "Custom Radius Slider (Live)..."},
                {"refl_enable", "Enable Water Reflection"},
                {"refl_low", "Low · Static (Zero CPU)"},
                {"refl_med", "Medium · Gentle Shimmer (Recommended)"},
                {"refl_high", "High · Dynamic Ripples"},
                {"pin_desktop", "Pin to Wallpaper (Never cover windows)"},
                {"pin_top", "Always on Top"},
                {"lock_pos", "Lock Position"},
                {"add_app", "Browse & Add App..."},
                {"auto_collect", "Auto-Collect on Start & Restore on Exit"},
                {"import_wizard", "Import Desktop Shortcuts..."},
                {"restore_all", "Restore Hidden Desktop Shortcuts"},
                {"reset_dock_pos", "Reset to Top Center"},
                {"reset_box_pos", "Reset to Top Right"},
                {"open_filebox", "Open File Box"},
                {"close_filebox", "Close File Box"},
                {"close_filebox_hint", "Close File Box (reopen from Conveyor or Tray)"},
                {"hide_dock", "Hide Conveyor (reopen from Tray)"},
                {"startup", "Launch GlassDesk at Startup"},
                {"exit_app", "Exit GlassDesk"},
                {"preset_lavender", "Lavender"},
                {"preset_sunset_orange", "Sunset Orange"},
                {"preset_cream_white", "Cream White"},
                {"preset_sakura_pink", "Sakura Pink"},
                {"preset_ice_blue", "Ice Blue"},
                {"preset_mint_green", "Mint Matcha"},
                {"preset_mist_gray", "Mist Gray"},
                {"preset_obsidian_dark", "Obsidian Dark"},
                {"custom_color", "Live Custom Color Picker..."},
                {"sync_all", "Sync Conveyor & File Box Style"},
                {"sync_taskbar", "Also Sync Windows Taskbar (TranslucentTB)"},
                {"frost_ice", "Ultra Clear (~18%)"},
                {"frost_clear", "Frosted Clear (~30% Recommended)"},
                {"frost_soft", "Soft Frost (~45%)"},
                {"frost_rich", "Rich Matte (~65%)"},
                {"frost_none", "Transparent (0%)"},
                {"frost_custom_slider", "Custom Opacity Slider (0-100% · {0}%)..."},
                {"opacity_dlg_title", "Custom Glass Opacity (Live Preview)"},
                {"opacity_dlg_label", "UI Opacity Level"},
                {"border_normal", "Normal Glass Hairline"},
                {"border_custom", "Custom Border Color (Live)..."},
                {"border_feather", "Feathered / Borderless Blend"},
                {"border_blend_menu", "Feather Blend Strength"},
                {"blend_30", "Subtle Blend (30%)"},
                {"blend_55", "Natural Blend (55% Recommended)"},
                {"blend_80", "Deep Blend (80%)"},
                {"blend_100", "Seamless Mist (100%)"},
                {"blend_custom_slider", "Custom Feather Blend Slider (0-100% · {0}%)..."},
                {"feather_dlg_title", "Feathered Edge Blend (Live Preview)"},
                {"feather_dlg_label", "Edge Feather Strength"},
                {"dock_display_menu", "Conveyor Display Mode"},
                {"dock_mode_normal", "Always Visible on Desktop"},
                {"dock_mode_drawer", "Top Drawer Mode (Pull from Top Edge)"},
                {"dock_handle_tip", "Click to open Conveyor drawer (drag apps to top edge to auto-open · Right-click for options)"},
                {"dock_btn_collapse", "Collapse Conveyor Drawer"},
                {"btn_settings_tip", "Open All Settings"},
                {"tray_open_settings", "⚙ All Settings..."},
                {"settings_title", "GlassDesk · Settings Center"},
                {"settings_nav_appearance", "Appearance"},
                {"settings_nav_dock", "Conveyor"},
                {"settings_nav_box", "File Box"},
                {"settings_nav_festival", "Festivals"},
                {"settings_nav_general", "General"},
                {"settings_live_badge", "Changes apply live and save automatically"},
                {"settings_reset_defaults", "Reset Defaults"},
                {"box_search_placeholder", "Search files or folders..."},
                {"box_search_empty", "No files matching \"{0}\""},
                {"box_search_clear_tip", "Clear search (Esc)"},
                {"dock_manage_menu", "Manage Conveyor ({0})"},
                {"dock_new", "+ New Conveyor..."},
                {"dock_rename", "Rename This Conveyor..."},
                {"dock_delete", "Delete This Conveyor"},
                {"dock_show_name_badge", "Show Top-Left Name Badge"},
                {"dock_use_custom_style", "Use Independent Custom Style"},
                {"dock_resize_tip", "Drag horizontally to resize conveyor width"},
                {"dock_badge_tip", "Double-click to rename this conveyor"},
                {"reveal_explorer", "Show in Explorer"},
                {"rename", "Rename..."},
                {"move_desktop", "Move Back to Desktop"},
                {"recycle", "Move to Recycle Bin"},
                {"new_folder_menu", "New Folder..."},
                {"sweep_desktop", "Collect Existing Desktop Files..."},
                {"open_storage_dir", "Open Storage Folder"},
                {"sort_mode", "Sort By"},
                {"sort_folders_recent", "Folders First · Most Recent"},
                {"sort_recent", "Last Modified"},
                {"sort_name", "Name (A-Z)"},
                {"refresh", "Refresh"},
                {"tray_show_dock", "Show Top App Conveyor"},
                {"tray_show_box", "Show 3×3 File Box"},
                {"tray_pin_all_desk", "Pin All Above Wallpaper"},
                {"tray_pin_all_top", "Float All on Top"},
                {"tray_reset_all", "Reset All Positions"},
                {"tray_open_cfg", "Open Config & Data Folder"},
                {"ok", "OK"},
                {"apply", "Apply"},
                {"cancel", "Cancel"},
                {"cancel_restore", "Cancel"},
                {"picker_color_title", "Live Frosted Color Picker"},
                {"picker_color_sub", "Hover across the palette to preview live; click to lock"},
                {"picker_border_title", "Custom Border Color"},
                {"picker_border_sub", "Hover to preview border color live; click to lock"},
                {"corner_dlg_title", "Conveyor Corner Radius (Live)"},
                {"corner_dlg_label", "Corner Radius"},
                {"pill_tag", "Pill"},
                {"quick_square", "Sharp"},
                {"quick_micro", "Micro"},
                {"quick_std", "Std"},
                {"quick_round", "Round"},
                {"quick_pill", "Pill"},
                {"order_title", "Manage App Order"},
                {"order_sub", "Drag items or use buttons to reorder; updates Conveyor live"},
                {"order_top", "Top"},
                {"order_up", "Up"},
                {"order_down", "Down"},
                {"order_bottom", "Bottom"},
                {"order_sort_az", "Sort A-Z"},
                {"order_remove", "Remove"},
                {"order_done", "Done"},
                {"wizard_title", "GlassDesk · Choose Conveyor Apps"},
                {"wizard_h1", "Welcome to GlassDesk · Select Shortcuts"},
                {"wizard_sub", "All desktop shortcuts are selected by default. Uncheck any you wish to keep on desktop."},
                {"wizard_count", "Selected {0} / {1} desktop shortcuts"},
                {"wizard_sel_all", "Select All"},
                {"wizard_desel_all", "Deselect All"},
                {"wizard_public", "Public Desktop"},
                {"wizard_hide_cb", "Hide selected desktop shortcuts after verifying launchability"},
                {"wizard_hide_note", "Safe: managed copies are verified first, and automatically restored to original positions on exit."},
                {"wizard_skip", "Skip"},
                {"wizard_confirm_n", "Confirm ({0})"},
                {"wizard_confirm_0", "Start Empty"}
            };

            all["ja"] = new Dictionary<string, string>
            {
                {"app_name", "GlassDesk 琉璃"},
                {"dock_title", "GlassDesk · アプリコンベア"},
                {"box_title", "ファイルボックス"},
                {"tray_tip", "GlassDesk（右クリックで設定 / ダブルクリックで前面表示）"},
                {"balloon_title", "GlassDesk 起動完了"},
                {"balloon_text", "上部コンベアと右上 3×3 ファイルボックスを壁紙上に配置しました。"},
                {"dock_grip_tip", "ドラッグで移動（右クリックで設定）"},
                {"dock_empty", "アプリのショートカットをここにドロップ"},
                {"dock_drop_hint", "+ ドロップしてコンベアに追加"},
                {"dock_icon_tip", "{0}\nクリックで起動 · 左右ドラッグで並替 · 右クリックで管理"},
                {"box_header_tip", "タイトルバーをドラッグして移動"},
                {"box_empty_1", "ファイルやフォルダをここにドロップ"},
                {"box_empty_2", "3×3 グリッド · ホイールで上下スクロール"},
                {"box_drop_move", "ドロップしてボックスへ移動"},
                {"box_drop_copy", "ドロップしてボックスへコピー"},
                {"box_btn_new_folder", "新規フォルダ"},
                {"box_btn_menu", "設定とテーマ"},
                {"box_btn_close", "ファイルボックスのみ閉じる"},
                {"box_btn_collapse", "サイドバーを格納"},
                {"box_handle_tip", "クリックしてファイルボックスを引き出す（ドラッグでも自動展開）"},
                {"box_mode_menu", "表示モード"},
                {"box_mode_card", "デスクトップカード（3×3 自由配置）"},
                {"box_mode_sidebar_right", "サイドバードロワー（右端・既定）"},
                {"box_mode_sidebar_left", "サイドバードロワー（左端）"},
                {"menu_language", "言語 / Language"},
                {"menu_color", "カラーテーマ"},
                {"menu_frost", "すりガラス透明度"},
                {"menu_border", "枠線スタイル"},
                {"menu_festival", "イベント・季節テーマ"},
                {"fest_enable", "季節演出システムを有効にする"},
                {"fest_mode_auto", "日時と地域で自動切替（{0}）"},
                {"fest_mode_spring_festival", "春節 · 赤提灯と金箔花火"},
                {"fest_mode_new_year", "お正月 · 星空花火とシャンパン光"},
                {"fest_mode_valentine", "バレンタイン · 薔薇とハート光"},
                {"fest_mode_sakura", "桜シーズン · 舞い散る桜吹雪"},
                {"fest_mode_mid_autumn", "中秋の名月 · 満月とランタン"},
                {"fest_mode_halloween", "ハロウィン · パンプキン灯とウィスプ"},
                {"fest_mode_christmas", "クリスマス · イルミネーション＆降雪"},
                {"fest_mode_naiwa", "ナイワ（奶蛙）· 爆笑インタラクティブ"},
                {"fest_mode_minecraft", "マインクラフト · ピクセル草＆経験値オーブ"},
                {"fest_naiwa_trigger", "ナイワの爆笑を再生"},
                {"fest_naiwa_tip", "クリックでナイワ爆笑ボイス再生！"},
                {"fest_name_naiwa", "ナイワ"},
                {"fest_name_minecraft", "マインクラフト"},
                {"fest_name_spring_festival", "春節"},
                {"fest_name_new_year", "お正月"},
                {"fest_name_valentine", "バレンタイン"},
                {"fest_name_sakura", "桜シーズン"},
                {"fest_name_mid_autumn", "中秋の名月"},
                {"fest_name_halloween", "ハロウィン"},
                {"fest_name_christmas", "クリスマスシーズン"},
                {"fest_name_none", "該当イベントなし"},
                {"fest_note_opacity", "透明度に連動・カラー設定の影響なし"},
                {"menu_speed", "スクロール速度"},
                {"menu_direction", "スクロール方向"},
                {"menu_width", "バーの幅"},
                {"menu_corner", "角丸の曲率"},
                {"menu_reflection", "水面反射"},
                {"menu_tray_refl", "コンベア水面反射"},
                {"menu_tray_corner", "コンベア角丸"},
                {"menu_scroll_mode", "スクロールモード"},
                {"mode_loop", "ループ自動スクロール"},
                {"mode_static", "固定表示 · ホイール自由スクロール"},
                {"mode_paged", "固定表示 · 循環ページ切替（ボタン＋ホイール）"},
                {"page_prev_tip", "前のページ（循環・ホイール対応）"},
                {"page_next_tip", "次のページ（循環・ホイール対応）"},
                {"menu_pause", "スクロール一時停止"},
                {"menu_resume", "スクロール再開"},
                {"menu_manage_order", "アプリの並び順を管理..."},
                {"menu_open_item", "{0} を開く"},
                {"menu_restore_one", "{0} をデスクトップに戻す"},
                {"menu_remove_one", "{0} を削除"},
                {"menu_speed_slow", "ゆっくり"},
                {"menu_speed_med", "標準（推奨）"},
                {"menu_speed_fast", "速め"},
                {"menu_speed_turbo", "高速"},
                {"menu_dir_left", "左へ流す"},
                {"menu_dir_right", "右へ流す"},
                {"menu_width_s", "コンパクト (580px)"},
                {"menu_width_m", "標準 (820px)"},
                {"menu_width_l", "ワイド (1040px)"},
                {"menu_width_xl", "ウルトラワイド (1280px)"},
                {"corner_0", "角型 (0px)"},
                {"corner_4", "微角丸 (4px)"},
                {"corner_10", "標準 (10px)"},
                {"corner_20", "なめらか (20px)"},
                {"corner_32", "大角丸 (32px)"},
                {"corner_pill", "カプセル型"},
                {"corner_slider", "曲率スライダー（リアルタイム）..."},
                {"refl_enable", "水面反射を有効にする"},
                {"refl_low", "低画質 · 静的（省電力）"},
                {"refl_med", "中画質 · ゆらめき（推奨）"},
                {"refl_high", "高画質 · ダイナミック波紋"},
                {"pin_desktop", "壁紙の上に固定（ウィンドウを隠さない）"},
                {"pin_top", "常に最前面に表示"},
                {"lock_pos", "位置をロック"},
                {"add_app", "アプリを追加..."},
                {"auto_collect", "起動時に自動収納 / 終了時に元の位置へ復元"},
                {"import_wizard", "デスクトップから選択して取り込む..."},
                {"restore_all", "隠したデスクトップアイコンを復元"},
                {"reset_dock_pos", "上部中央に戻す"},
                {"reset_box_pos", "右上に戻す"},
                {"open_filebox", "ファイルボックスを開く"},
                {"close_filebox", "ファイルボックスを閉じる"},
                {"close_filebox_hint", "ファイルボックスを閉じる"},
                {"hide_dock", "コンベアを隠す"},
                {"startup", "Windows 起動時に自動起動"},
                {"exit_app", "GlassDesk を終了"},
                {"preset_lavender", "ラベンダー"},
                {"preset_sunset_orange", "サンセットオレンジ"},
                {"preset_cream_white", "クリームホワイト"},
                {"preset_sakura_pink", "サクラピンク"},
                {"preset_ice_blue", "アイスブルー"},
                {"preset_mint_green", "ミント抹茶"},
                {"preset_mist_gray", "ミストグレー"},
                {"preset_obsidian_dark", "オブシディアン"},
                {"custom_color", "リアルタイムカラーピッカー..."},
                {"sync_all", "コンベアとファイルボックスを同期"},
                {"sync_taskbar", "タスクバーも同期 (TranslucentTB)"},
                {"frost_ice", "極薄 (~18%)"},
                {"frost_clear", "クリア (~30% 推奨)"},
                {"frost_soft", "ソフト (~45%)"},
                {"frost_rich", "マット (~65%)"},
                {"frost_none", "透明 (0%)"},
                {"frost_custom_slider", "カスタム透明度スライダー (0-100% · {0}%)..."},
                {"opacity_dlg_title", "透明度カスタマイズ（リアルタイム反映）"},
                {"opacity_dlg_label", "ウィンドウ透明度"},
                {"border_normal", "標準ガラス枠線"},
                {"border_custom", "カスタム枠線色（リアルタイム）..."},
                {"border_feather", "フェザー / 枠線なし（背景融合）"},
                {"border_blend_menu", "背景への馴染み度"},
                {"blend_30", "控えめ (30%)"},
                {"blend_55", "自然 (55% 推奨)"},
                {"blend_80", "深め (80%)"},
                {"blend_100", "シームレス (100%)"},
                {"blend_custom_slider", "カスタムぼかし度スライダー (0-100% · {0}%)..."},
                {"feather_dlg_title", "エッジ霧化フェザー度（リアルタイム）"},
                {"feather_dlg_label", "霧化ブレンド強度"},
                {"dock_display_menu", "コンベア表示モード"},
                {"dock_mode_normal", "常時表示モード"},
                {"dock_mode_drawer", "上部ドロワーモード（上端から引き出す）"},
                {"dock_handle_tip", "クリックしてコンベアを引き出す（ドラッグでも自動展開）"},
                {"dock_btn_collapse", "コンベアを格納"},
                {"btn_settings_tip", "設定センターを開く"},
                {"tray_open_settings", "⚙ すべての設定..."},
                {"settings_title", "GlassDesk · 設定センター"},
                {"settings_nav_appearance", "外観とガラス"},
                {"settings_nav_dock", "コンベア"},
                {"settings_nav_box", "ファイルボックス"},
                {"settings_nav_festival", "季節とテーマ"},
                {"settings_nav_general", "一般と言語"},
                {"settings_live_badge", "変更は即座に反映・自動保存されます"},
                {"settings_reset_defaults", "初期設定に戻す"},
                {"box_search_placeholder", "ファイルやフォルダを検索..."},
                {"box_search_empty", "「{0}」に一致するファイルがありません"},
                {"box_search_clear_tip", "検索をクリア (Esc)"},
                {"dock_manage_menu", "コンベア管理（{0}）"},
                {"dock_new", "＋ 新しいコンベア..."},
                {"dock_rename", "名前を変更..."},
                {"dock_delete", "このコンベアを削除"},
                {"dock_show_name_badge", "左上に名前バッジを表示"},
                {"dock_use_custom_style", "独自のカスタムスタイルを使用"},
                {"dock_resize_tip", "左右にドラッグして幅を調整"},
                {"dock_badge_tip", "ダブルクリックで名前を変更"},
                {"reveal_explorer", "エクスプローラーで表示"},
                {"rename", "名前の変更..."},
                {"move_desktop", "デスクトップへ戻す"},
                {"recycle", "ごみ箱へ移動"},
                {"new_folder_menu", "新規フォルダ..."},
                {"sweep_desktop", "デスクトップのファイルを一括収納..."},
                {"open_storage_dir", "保存フォルダを開く"},
                {"sort_mode", "並び替え"},
                {"sort_folders_recent", "フォルダ優先 · 更新日時順"},
                {"sort_recent", "更新日時順"},
                {"sort_name", "名前順"},
                {"refresh", "更新"},
                {"tray_show_dock", "上部コンベアを表示"},
                {"tray_show_box", "3×3 ファイルボックスを表示"},
                {"tray_pin_all_desk", "すべて壁紙上に固定"},
                {"tray_pin_all_top", "すべて最前面表示"},
                {"tray_reset_all", "位置をリセット"},
                {"tray_open_cfg", "設定フォルダを開く"},
                {"ok", "OK"},
                {"apply", "適用"},
                {"cancel", "キャンセル"},
                {"cancel_restore", "戻す"},
                {"picker_color_title", "リアルタイムカラーピッカー"},
                {"picker_color_sub", "パレットにカーソルを合わせると即座にプレビューされます"},
                {"picker_border_title", "カスタム枠線色"},
                {"picker_border_sub", "カーソル移動で枠線色をリアルタイムプレビュー"},
                {"corner_dlg_title", "角丸の曲率（リアルタイム）"},
                {"corner_dlg_label", "角丸半径"},
                {"pill_tag", "カプセル"},
                {"quick_square", "角型"},
                {"quick_micro", "微丸"},
                {"quick_std", "標準"},
                {"quick_round", "丸め"},
                {"quick_pill", "カプセル"},
                {"order_title", "アプリの並び順管理"},
                {"order_sub", "ドラッグまたはボタンで並べ替えると即座に反映されます"},
                {"order_top", "先頭"},
                {"order_up", "上へ"},
                {"order_down", "下へ"},
                {"order_bottom", "末尾"},
                {"order_sort_az", "A-Z順"},
                {"order_remove", "削除"},
                {"order_done", "完了"},
                {"wizard_title", "GlassDesk · アプリ選択"},
                {"wizard_h1", "コンベアに入れるアプリを選択"},
                {"wizard_sub", "不要なショートカットのチェックを外して確定してください。"},
                {"wizard_count", "{0} / {1} 件選択中"},
                {"wizard_sel_all", "全選択"},
                {"wizard_desel_all", "全解除"},
                {"wizard_public", "パブリック"},
                {"wizard_hide_cb", "動作確認後にデスクトップから元アイコンを隠す"},
                {"wizard_hide_note", "終了時に自動で元の位置へ復元されます。"},
                {"wizard_skip", "スキップ"},
                {"wizard_confirm_n", "確定 ({0})"},
                {"wizard_confirm_0", "空で開始"}
            };

            all["ko"] = new Dictionary<string, string>
            {
                {"app_name", "GlassDesk"},
                {"dock_title", "GlassDesk · 앱 컨베이어"},
                {"box_title", "파일 보관함"},
                {"tray_tip", "GlassDesk (우클릭 메뉴 / 더블클릭 앞면 표시)"},
                {"balloon_title", "GlassDesk 준비 완료"},
                {"balloon_text", "상단 앱 컨베이어와 우측 상단 3×3 파일 보관함이 배경화면 위에 표시되었습니다."},
                {"dock_grip_tip", "드래그하여 이동 (우클릭 설정)"},
                {"dock_empty", "앱 바로가기를 여기에 드롭하세요"},
                {"dock_drop_hint", "+ 놓아서 컨베이어에 추가"},
                {"dock_icon_tip", "{0}\n클릭 실행 · 좌우 드래그 순서변경 · 우클릭 관리"},
                {"box_header_tip", "제목 표시줄을 드래그하여 이동"},
                {"box_empty_1", "파일이나 폴더를 여기로 드롭하세요"},
                {"box_empty_2", "3×3 그리드 · 마우스 휠로 스크롤"},
                {"box_drop_move", "놓아서 보관함으로 이동"},
                {"box_drop_copy", "놓아서 보관함으로 복사"},
                {"box_btn_new_folder", "새 폴더"},
                {"box_btn_menu", "설정 및 테마"},
                {"box_btn_close", "파일 보관함만 닫기"},
                {"box_btn_collapse", "사이드바 서랍 접기"},
                {"box_handle_tip", "클릭하여 파일 보관함 열기 (파일을 가장자리로 끌면 자동 열림)"},
                {"box_mode_menu", "보관함 모드"},
                {"box_mode_card", "바탕화면 카드 모드 (3×3 자유 이동)"},
                {"box_mode_sidebar_right", "사이드바 서랍 (오른쪽 가장자리 · 기본)"},
                {"box_mode_sidebar_left", "사이드바 서랍 (왼쪽 가장자리)"},
                {"menu_language", "언어 / Language"},
                {"menu_color", "색상 테마"},
                {"menu_frost", "불투명도"},
                {"menu_border", "테두리 스타일"},
                {"menu_festival", "축제 · 시즌 테마"},
                {"fest_enable", "축제 분위기 시스템 켜기"},
                {"fest_mode_auto", "날짜 및 지역 자동 감지 ({0})"},
                {"fest_mode_spring_festival", "설날 · 붉은 초롱과 금박 불꽃"},
                {"fest_mode_new_year", "새해 · 자정 불꽃놀이와 샴페인 빛"},
                {"fest_mode_valentine", "밸런타인 · 장미 꽃잎과 하트 빛"},
                {"fest_mode_sakura", "벚꽃 시즌 · 흩날리는 벚꽃잎"},
                {"fest_mode_mid_autumn", "추석 · 보름달과 풍등"},
                {"fest_mode_halloween", "할로윈 · 호박 불빛과 도깨비불"},
                {"fest_mode_christmas", "크리스마스 · 전구 & 눈 내리는 밤"},
                {"fest_mode_naiwa", "나이와(奶蛙) · 인터랙티브 폭소 테마"},
                {"fest_mode_minecraft", "마인크래프트 · 픽셀 블록 & 경험치 구슬"},
                {"fest_naiwa_trigger", "나이와 폭소 사운드 재생"},
                {"fest_naiwa_tip", "클릭하면 나이와 원본 폭소 재생!"},
                {"fest_name_naiwa", "나이와"},
                {"fest_name_minecraft", "마인크래프트"},
                {"fest_name_spring_festival", "설날"},
                {"fest_name_new_year", "새해"},
                {"fest_name_valentine", "밸런타인"},
                {"fest_name_sakura", "벚꽃 시즌"},
                {"fest_name_mid_autumn", "추석"},
                {"fest_name_halloween", "할로윈"},
                {"fest_name_christmas", "크리스마스 시즌"},
                {"fest_name_none", "진행 중인 축제 없음"},
                {"fest_note_opacity", "투명도 연동 · 색상 프리셋과 독립 적용"},
                {"menu_speed", "스크롤 속도"},
                {"menu_direction", "스크롤 방향"},
                {"menu_width", "가로 너비"},
                {"menu_corner", "모서리 둥글기"},
                {"menu_reflection", "수면 반사"},
                {"menu_tray_refl", "컨베이어 수면 반사"},
                {"menu_tray_corner", "컨베이어 모서리 둥글기"},
                {"menu_scroll_mode", "스크롤 모드"},
                {"mode_loop", "순환 자동 스크롤"},
                {"mode_static", "고정 · 휠 자유 스크롤"},
                {"mode_paged", "고정 · 순환 페이지 전환 (버튼 + 휠)"},
                {"page_prev_tip", "이전 페이지 (순환 · 마우스 휠 지원)"},
                {"page_next_tip", "다음 페이지 (순환 · 마우스 휠 지원)"},
                {"menu_pause", "스크롤 일시정지"},
                {"menu_resume", "스크롤 재개"},
                {"menu_manage_order", "앱 순서 관리..."},
                {"menu_open_item", "{0} 열기"},
                {"menu_restore_one", "{0} 바탕화면으로 복원"},
                {"menu_remove_one", "{0} 제거"},
                {"menu_speed_slow", "느리게"},
                {"menu_speed_med", "보통 (권장)"},
                {"menu_speed_fast", "빠르게"},
                {"menu_speed_turbo", "매우 빠르게"},
                {"menu_dir_left", "왼쪽으로"},
                {"menu_dir_right", "오른쪽으로"},
                {"corner_0", "직각 (0px)"},
                {"corner_4", "미세 둥글기 (4px)"},
                {"corner_10", "표준 (10px)"},
                {"corner_20", "부드럽게 (20px)"},
                {"corner_32", "큰 둥글기 (32px)"},
                {"corner_pill", "캡슐형"},
                {"corner_slider", "사용자 지정 슬라이더..."},
                {"refl_enable", "수면 반사 켜기"},
                {"refl_low", "낮음 · 정적 (절전)"},
                {"refl_med", "보통 · 은은한 물결 (권장)"},
                {"refl_high", "높음 · 실시간 물결"},
                {"pin_desktop", "배경화면 위에 고정"},
                {"pin_top", "항상 위에 표시"},
                {"lock_pos", "위치 잠금"},
                {"add_app", "앱 찾아보기 추가..."},
                {"auto_collect", "시작 시 자동 수납 / 종료 시 원위치 복원"},
                {"import_wizard", "바탕화면 바로가기 선택 가져오기..."},
                {"restore_all", "숨긴 바탕화면 바로가기 복원"},
                {"reset_dock_pos", "상단 중앙으로 초기화"},
                {"reset_box_pos", "우측 상단으로 초기화"},
                {"open_filebox", "파일 보관함 열기"},
                {"close_filebox", "파일 보관함 닫기"},
                {"close_filebox_hint", "파일 보관함 닫기"},
                {"hide_dock", "컨베이어 숨기기"},
                {"startup", "Windows 시작 시 자동 실행"},
                {"exit_app", "GlassDesk 종료"},
                {"preset_lavender", "라벤더"},
                {"preset_sunset_orange", "선셋 오렌지"},
                {"preset_cream_white", "크림 화이트"},
                {"preset_sakura_pink", "사쿠라 핑크"},
                {"preset_ice_blue", "아이스 블루"},
                {"preset_mint_green", "민트 말차"},
                {"preset_mist_gray", "미스트 그레이"},
                {"preset_obsidian_dark", "옵시디언 다크"},
                {"custom_color", "실시간 색상 선택기..."},
                {"sync_all", "컨베이어와 보관함 스타일 동기화"},
                {"sync_taskbar", "작업 표시줄 동기화 (TranslucentTB)"},
                {"frost_ice", "초투명 (~18%)"},
                {"frost_clear", "맑은 유리 (~30% 권장)"},
                {"frost_soft", "부드러운 유리 (~45%)"},
                {"frost_rich", "진한 매트 (~65%)"},
                {"frost_none", "완전 투명 (0%)"},
                {"frost_custom_slider", "사용자 지정 투명도 슬라이더 (0-100% · {0}%)..."},
                {"opacity_dlg_title", "유리 투명도 조절 (실시간 미리보기)"},
                {"opacity_dlg_label", "전체 투명도"},
                {"border_normal", "기본 유리 테두리"},
                {"border_custom", "사용자 지정 테두리 색..."},
                {"border_feather", "페더 / 테두리 없음 (배경 융합)"},
                {"border_blend_menu", "배경 융합 정도"},
                {"blend_30", "약하게 (30%)"},
                {"blend_55", "자연스럽게 (55% 권장)"},
                {"blend_80", "깊게 (80%)"},
                {"blend_100", "완전 무경계 (100%)"},
                {"blend_custom_slider", "사용자 지정 블렌드 슬라이더 (0-100% · {0}%)..."},
                {"feather_dlg_title", "페더 블렌드 강도 (실시간 미리보기)"},
                {"feather_dlg_label", "가장자리 블렌드 정도"},
                {"dock_display_menu", "컨베이어 표시 모드"},
                {"dock_mode_normal", "바탕화면 상시 표시"},
                {"dock_mode_drawer", "상단 서랍 모드 (위쪽 가장자리에서 열기)"},
                {"dock_handle_tip", "클릭하여 컨베이어 열기 (앱을 상단으로 끌면 자동 열림)"},
                {"dock_btn_collapse", "컨베이어 서랍 접기"},
                {"btn_settings_tip", "전체 설정 센터 열기"},
                {"tray_open_settings", "⚙ 전체 설정..."},
                {"settings_title", "GlassDesk · 설정 센터"},
                {"settings_nav_appearance", "외관 및 유리"},
                {"settings_nav_dock", "컨베이어"},
                {"settings_nav_box", "파일 보관함"},
                {"settings_nav_festival", "시즌 및 테마"},
                {"settings_nav_general", "일반 및 언어"},
                {"settings_live_badge", "모든 변경 사항은 즉시 적용 및 자동 저장됩니다"},
                {"settings_reset_defaults", "기본값 복원"},
                {"box_search_placeholder", "파일 또는 폴더 검색..."},
                {"box_search_empty", "\"{0}\"와(과) 일치하는 파일 없음"},
                {"box_search_clear_tip", "검색 지우기 (Esc)"},
                {"dock_manage_menu", "컨베이어 관리 ({0})"},
                {"dock_new", "+ 새 컨베이어..."},
                {"dock_rename", "이름 바꾸기..."},
                {"dock_delete", "이 컨베이어 삭제"},
                {"dock_show_name_badge", "왼쪽 상단에 이름 배지 표시"},
                {"dock_use_custom_style", "독립 사용자 지정 스타일 사용"},
                {"dock_resize_tip", "좌우로 드래그하여 길이 조절"},
                {"dock_badge_tip", "더블클릭하여 이름 변경"},
                {"reveal_explorer", "탐색기에서 표시"},
                {"rename", "이름 바꾸기..."},
                {"move_desktop", "바탕화면으로 되돌리기"},
                {"recycle", "휴지통으로 이동"},
                {"new_folder_menu", "새 폴더..."},
                {"sweep_desktop", "바탕화면 파일 일괄 정리..."},
                {"open_storage_dir", "보관함 폴더 열기"},
                {"sort_mode", "정렬 기준"},
                {"sort_folders_recent", "폴더 우선 · 최신순"},
                {"sort_recent", "최근 수정순"},
                {"sort_name", "이름순"},
                {"refresh", "새로 고침"},
                {"tray_show_dock", "상단 컨베이어 표시"},
                {"tray_show_box", "3×3 파일 보관함 표시"},
                {"tray_pin_all_desk", "모두 배경화면 위에 고정"},
                {"tray_pin_all_top", "모두 항상 위에 표시"},
                {"tray_reset_all", "모든 위치 초기화"},
                {"tray_open_cfg", "설정 폴더 열기"},
                {"ok", "확인"},
                {"apply", "적용"},
                {"cancel", "취소"},
                {"cancel_restore", "취소"},
                {"picker_color_title", "실시간 색상 선택기"},
                {"picker_color_sub", "팔레트 위로 마우스를 움직이면 즉시 미리보기 됩니다"},
                {"picker_border_title", "사용자 지정 테두리 색상"},
                {"picker_border_sub", "마우스를 움직여 테두리 색을 실시간 미리보기"},
                {"corner_dlg_title", "모서리 둥글기 (실시간)"},
                {"corner_dlg_label", "반경"},
                {"pill_tag", "캡슐"},
                {"quick_square", "직각"},
                {"quick_micro", "미세"},
                {"quick_std", "표준"},
                {"quick_round", "둥글"},
                {"quick_pill", "캡슐"},
                {"order_title", "앱 순서 관리"},
                {"order_sub", "항목을 드래그하거나 버튼으로 순서를 변경하세요"},
                {"order_top", "맨 위"},
                {"order_up", "위로"},
                {"order_down", "아래로"},
                {"order_bottom", "맨 아래"},
                {"order_sort_az", "이름순"},
                {"order_remove", "제거"},
                {"order_done", "완료"},
                {"wizard_title", "GlassDesk · 앱 선택"},
                {"wizard_h1", "컨베이어에 넣을 바로가기 선택"},
                {"wizard_sub", "원하지 않는 앱의 체크를 해제한 뒤 확인을 누르세요."},
                {"wizard_count", "{0} / {1}개 선택됨"},
                {"wizard_sel_all", "전체 선택"},
                {"wizard_desel_all", "전체 해제"},
                {"wizard_public", "공용 바탕화면"},
                {"wizard_hide_cb", "실행 확인 후 바탕화면에서 선택한 아이콘 숨기기"},
                {"wizard_hide_note", "프로그램 종료 시 자동으로 원래 위치에 복원됩니다."},
                {"wizard_skip", "건너뛰기"},
                {"wizard_confirm_n", "확인 ({0})"},
                {"wizard_confirm_0", "비우고 시작"}
            };

            all["es"] = CreateLatinLang(
                "GlassDesk", "Caja de archivos", "Idioma", "Tema de color", "Opacidad", "Estilo de borde",
                "Modo de desplazamiento", "Desplazamiento continuo", "Fijo (rueda del ratón)",
                "Ordenar aplicaciones...", "Velocidad", "Dirección", "Ancho", "Radio de esquina",
                "Reflejo de agua", "Activar reflejo de agua", "Baja · Estática", "Media · Suave", "Alta · Ondas",
                "Fijar sobre el fondo", "Siempre visible", "Bloquear posición",
                "Recoger al iniciar / Restaurar al salir", "Importar accesos directos...", "Restaurar accesos ocultos",
                "Abrir caja de archivos", "Cerrar caja de archivos", "Ocultar cinta",
                "Iniciar con Windows", "Salir de GlassDesk",
                "Borde normal", "Color de borde personalizado...", "Difuminado / Sin borde", "Nivel de fusión",
                "Selector de color en vivo", "Color de borde", "Aplicar", "Cancelar", "Listo",
                "Suelta archivos o carpetas aquí", "Arrastra accesos directos aquí", "Nueva carpeta",
                "Mostrar cinta superior", "Mostrar caja 3×3", "Restablecer posiciones");

            all["fr"] = CreateLatinLang(
                "GlassDesk", "Boîte de fichiers", "Langue", "Thème de couleur", "Opacité du verre", "Style de bordure",
                "Mode de défilement", "Défilement en boucle", "Fixe (molette)",
                "Ordre des applications...", "Vitesse", "Direction", "Largeur", "Rayon des coins",
                "Reflet d'eau", "Activer le reflet d'eau", "Bas · Statique", "Moyen · Doux", "Haut · Ondulations",
                "Épingler sur le fond d'écran", "Toujours au premier plan", "Verrouiller la position",
                "Ranger au démarrage / Restaurer à la sortie", "Importer des raccourcis...", "Restaurer les raccourcis",
                "Ouvrir la boîte de fichiers", "Fermer la boîte de fichiers", "Masquer le convoyeur",
                "Lancer avec Windows", "Quitter GlassDesk",
                "Bordure normale", "Couleur de bordure...", "Flou / Sans bordure", "Intensité de fusion",
                "Sélecteur de couleur en direct", "Couleur de bordure", "Appliquer", "Annuler", "Terminé",
                "Déposez des fichiers ou dossiers ici", "Déposez des raccourcis ici", "Nouveau dossier",
                "Afficher le convoyeur", "Afficher la boîte 3×3", "Réinitialiser les positions");

            all["de"] = CreateLatinLang(
                "GlassDesk", "Datei-Box", "Sprache", "Farbthema", "Glas-Deckkraft", "Rahmenstil",
                "Scrollmodus", "Endlos-Laufband", "Statisch (Mausrad)",
                "App-Reihenfolge verwalten...", "Geschwindigkeit", "Richtung", "Breite", "Eckenradius",
                "Wasserreflexion", "Wasserreflexion aktivieren", "Niedrig · Statisch", "Mittel · Sanft", "Hoch · Wellen",
                "Über Hintergrundbild fixieren", "Immer im Vordergrund", "Position sperren",
                "Beim Start sammeln / Beim Beenden wiederherstellen", "Verknüpfungen importieren...", "Verknüpfungen wiederherstellen",
                "Datei-Box öffnen", "Datei-Box schließen", "Laufband ausblenden",
                "Mit Windows starten", "GlassDesk beenden",
                "Normaler Glasrand", "Eigene Rahmenfarbe...", "Weich / Rahmenlos", "Übergangsstärke",
                "Live-Farbwähler", "Rahmenfarbe", "Übernehmen", "Abbrechen", "Fertig",
                "Dateien oder Ordner hier ablegen", "Verknüpfungen hier ablegen", "Neuer Ordner",
                "App-Laufband anzeigen", "3×3 Datei-Box anzeigen", "Positionen zurücksetzen");

            all["ru"] = CreateLatinLang(
                "GlassDesk", "Хранилище файлов", "Язык", "Цветовая тема", "Прозрачность", "Стиль рамки",
                "Режим прокрутки", "Непрерывная лента", "Фиксированный (колёсико)",
                "Порядок приложений...", "Скорость", "Направление", "Ширина", "Скругление углов",
                "Отражение в воде", "Включить отражение", "Низкое · Статика", "Среднее · Блик", "Высокое · Волны",
                "Закрепить поверх обоев", "Поверх всех окон", "Заблокировать позицию",
                "Собирать при запуске / Восстанавливать при выходе", "Импорт ярлыков...", "Восстановить ярлыки",
                "Открыть хранилище", "Закрыть хранилище", "Скрыть ленту",
                "Запуск с Windows", "Выход из GlassDesk",
                "Обычная рамка", "Свой цвет рамки...", "Размытие / Без рамки", "Степень слияния",
                "Живая палитра цветов", "Цвет рамки", "Применить", "Отмена", "Готово",
                "Перетащите файлы или папки сюда", "Перетащите ярлыки сюда", "Новая папка",
                "Показать ленту", "Показать хранилище 3×3", "Сбросить позиции");

            all["pt"] = CreateLatinLang(
                "GlassDesk", "Caixa de Arquivos", "Idioma", "Tema de Cor", "Opacidade", "Estilo de Borda",
                "Modo de Rolagem", "Esteira Contínua", "Fixo (Roda do Mouse)",
                "Organizar Ordem dos Apps...", "Velocidade", "Direção", "Largura", "Raio dos Cantos",
                "Reflexo na Água", "Ativar Reflexo na Água", "Baixa · Estático", "Média · Suave", "Alta · Ondas",
                "Fixar sobre o Papel de Parede", "Sempre no Topo", "Travar Posição",
                "Coletar ao Iniciar / Restaurar ao Sair", "Importar Atalhos...", "Restaurar Atalhos Ocultos",
                "Abrir Caixa de Arquivos", "Fechar Caixa de Arquivos", "Ocultar Esteira",
                "Iniciar com o Windows", "Sair do GlassDesk",
                "Borda Normal", "Cor da Borda Personalizada...", "Suave / Sem Borda", "Nível de Fusão",
                "Seletor de Cor ao Vivo", "Cor da Borda", "Aplicar", "Cancelar", "Concluir",
                "Arraste arquivos ou pastas aqui", "Arraste atalhos aqui", "Nova Pasta",
                "Mostrar Esteira Superior", "Mostrar Caixa 3×3", "Redefinir Posições");

            all["it"] = CreateLatinLang(
                "GlassDesk", "Box File", "Lingua", "Tema Colore", "Opacità Vetro", "Stile Bordo",
                "Modalità Scorrimento", "Scorrimento Continuo", "Fisso (Rotella Mouse)",
                "Gestisci Ordine App...", "Velocità", "Direzione", "Larghezza", "Raggio Angoli",
                "Riflesso Acqua", "Attiva Riflesso Acqua", "Bassa · Statico", "Media · Morbido", "Alta · Onde",
                "Fissa sopra lo Sfondo", "Sempre in Primo Piano", "Blocca Posizione",
                "Raccogli all'Avvio / Ripristina all'Uscita", "Importa Collegamenti...", "Ripristina Collegamenti",
                "Apri Box File", "Chiudi Box File", "Nascondi Barra",
                "Avvia con Windows", "Esci da GlassDesk",
                "Bordo Normale", "Colore Bordo Personalizzato...", "Sfumato / Senza Bordo", "Intensità Fusione",
                "Selettore Colore Live", "Colore Bordo", "Applica", "Annulla", "Fatto",
                "Trascina qui file o cartelle", "Trascina qui collegamenti", "Nuova Cartella",
                "Mostra Barra Superiore", "Mostra Box 3×3", "Ripristina Posizioni");

            all["vi"] = CreateLatinLang(
                "GlassDesk", "Hộp Lưu Trữ", "Ngôn ngữ", "Màu chủ đề", "Độ mờ kính", "Kiểu viền",
                "Chế độ cuộn", "Cuộn vòng liên tục", "Cố định (cuộn bằng con lăn)",
                "Sắp xếp thứ tự ứng dụng...", "Tốc độ cuộn", "Hướng cuộn", "Chiều rộng", "Độ bo góc",
                "Phản chiếu mặt nước", "Bật phản chiếu mặt nước", "Thấp · Tĩnh", "Trung bình · Nhẹ", "Cao · Gợn sóng",
                "Ghim trên hình nền", "Luôn nổi trên cùng", "Khóa vị trí",
                "Tự thu gọn khi mở / Khôi phục khi thoát", "Chọn lối tắt từ Desktop...", "Khôi phục lối tắt đã ẩn",
                "Mở Hộp Lưu Trữ", "Đóng Hộp Lưu Trữ", "Ẩn thanh ứng dụng",
                "Khởi động cùng Windows", "Thoát GlassDesk",
                "Viền kính chuẩn", "Màu viền tùy chỉnh...", "Mờ / Không viền", "Mức độ hòa nền",
                "Bảng màu trực tiếp", "Màu viền tùy chỉnh", "Áp dụng", "Hủy", "Xong",
                "Kéo thả tệp hoặc thư mục vào đây", "Kéo thả lối tắt vào đây", "Thư mục mới",
                "Hiện thanh ứng dụng", "Hiện hộp 3×3", "Đặt lại vị trí");

            ApplyV15Strings(all);
            ApplyV151Strings(all);
            ApplyV152Strings(all);
            ApplyV153Strings(all);
            ApplyV160Strings(all);
            return all;
        }

        private static void PutV151(
            Dictionary<string, string> dict,
            string menuMat, string matFrosted, string matLiquid,
            string matCardTitle, string matLabel, string matDesc,
            string layoutMenu, string layoutBtn, string layoutTitle,
            string layoutOk, string layoutPartial, string layoutEmpty,
            string wdTitle, string wdDesc)
        {
            dict["menu_material"] = menuMat;
            dict["mat_frosted"] = matFrosted;
            dict["mat_liquid"] = matLiquid;
            dict["mat_card_title"] = matCardTitle;
            dict["mat_label"] = matLabel;
            dict["mat_desc"] = matDesc;
            dict["layout_capture_menu"] = layoutMenu;
            dict["layout_capture_btn"] = layoutBtn;
            dict["layout_capture_title"] = layoutTitle;
            dict["layout_capture_ok"] = layoutOk;
            dict["layout_capture_partial"] = layoutPartial;
            dict["layout_capture_empty"] = layoutEmpty;
            dict["watchdog_title"] = wdTitle;
            dict["watchdog_desc"] = wdDesc;
        }

        private static void ApplyV151Strings(Dictionary<string, Dictionary<string, string>> all)
        {
            PutV151(all["zh-CN"],
                "玻璃材质", "磨砂玻璃", "液态玻璃（水晶折射）",
                "玻璃材质风格（磨砂 / 液态玻璃）", "当前材质",
                "液态玻璃采用高通透水晶折射、菲涅尔亮边、顶部弧形镜面高光与克制棱镜微彩边，鼠标滑过呈现柔和追光反光（静止自动休眠零耗电）。",
                "📌 记录当前桌面布局", "📌 记录当前桌面布局", "桌面布局快照",
                "已精确记录当前桌面 {0} 个图标的原始坐标与排序！下次退出或强杀进程时将严格按此位置还原。",
                "已记录当前桌面可见的 {0} 个图标坐标（另有 {1} 个快捷方式正收纳在传送带中，保留各自原坐标）。\n\n提示：如需重新校准所有历史图标位置，请先点「立即还原桌面图标」→ 在桌面排好顺序 → 再点本按钮。",
                "未能读取到桌面上的可见图标（若图标已全部收纳，请先点击「立即还原桌面图标」排好后再记录）。",
                "强杀进程守护还原（任务管理器结束任务兜底）",
                "启用单文件 0% CPU 内核等待守护：即使在任务管理器强制结束进程或意外崩溃，也会自动原位还原快捷方式并刷新图标");

            PutV151(all["zh-TW"],
                "玻璃材質", "磨砂玻璃", "液態玻璃（水晶折射）",
                "玻璃材質風格（磨砂 / 液態玻璃）", "目前材質",
                "液態玻璃採用高通透水晶折射、菲涅爾亮邊、頂部弧形鏡面高光與克制稜鏡微彩邊，滑鼠經過呈現柔和追光反光（靜止自動休眠）。",
                "📌 記錄目前桌面版面", "📌 記錄目前桌面版面", "桌面版面快照",
                "已精確記錄目前桌面 {0} 個圖示的原始座標與排序！下次退出或強制結束時將嚴格還原。",
                "已記錄目前可見的 {0} 個圖示座標（另有 {1} 個捷徑正收納在傳送帶中）。\n\n提示：如需重新校準，請先「立即還原桌面圖示」→ 排好順序 → 再點本按鈕。",
                "未能讀取桌面可見圖示，請先還原桌面圖示並排好後再記錄。",
                "強制結束守護還原（工作管理員結束工作備援）",
                "啟用單檔 0% CPU 核心等待守護：即使強制結束或異常閃退，仍會自動原位還原捷徑並刷新圖示");

            PutV151(all["en"],
                "Glass Material", "Frosted Glass", "Liquid Glass (Crystal)",
                "Glass Material (Frosted / Liquid Glass)", "Active Material",
                "Liquid Glass blends high-clarity crystal refraction, Fresnel rim brightening, curved specular meniscus, subtle prismatic edge dispersion, and cursor-tracking glint (auto-sleeps when idle).",
                "📌 Pin Current Desktop Layout", "📌 Pin Current Desktop Layout", "Desktop Layout Snapshot",
                "Pinned exact coordinates and order for {0} desktop icons! Future exits or force-kills will strictly restore this layout.",
                "Pinned {0} visible desktop icons ({1} collected shortcuts remain safely tracked).\n\nTip: to calibrate legacy icons, click Restore Desktop Shortcuts → arrange them → click Pin Current Desktop Layout.",
                "No visible desktop icons found. Restore hidden shortcuts first, arrange them, then click again.",
                "Force-Kill Watchdog Restore",
                "Runs a single-file 0% CPU kernel wait guard that automatically restores shortcuts and refreshes icons even if terminated via Task Manager");

            PutV151(all["ja"],
                "ガラス質感", "すりガラス", "リキッドガラス（水晶屈折）",
                "ガラス質感（すりガラス / リキッドガラス）", "現在の質感",
                "高透過レンズ、フレネル縁ハイライト、曲面鏡面反射、控えめなプリズム彩光、カーソル追従グレアを備えます（待機時は自動休止）。",
                "📌 現在のデスクトップ配置を記録", "📌 現在のデスクトップ配置を記録", "デスクトップ配置スナップショット",
                "{0} 個のデスクトップアイコンの座標と並び順を記録しました！終了・強制終了時に厳密復元します。",
                "表示中の {0} 個を記録しました（{1} 個はコンベアに収納中）。全アイコンを再調整する場合は先に「すべて復元」して並べてから押してください。",
                "表示中のアイコンを取得できませんでした。先に復元して並べてから記録してください。",
                "強制終了時の自動復元ガード",
                "0% CPU のカーネル待機ガードで、タスクマネージャー強制終了時でも元の位置とアイコンを復元します");

            PutV151(all["ko"],
                "유리 재질", "서리 유리 (Frosted)", "리퀴드 글래스 (Liquid)",
                "유리 재질 스타일 (서리 / 리퀴드 글래스)", "현재 재질",
                "고투명 크리스털 굴절, 프레넬 테두리 광택, 상단 곡면 하이라이트, 절제된 프리즘 분산 및 커서 추적 반사광을 제공합니다 (유휴 시 자동 절전).",
                "📌 현재 바탕화면 배치 기록", "📌 현재 바탕화면 배치 기록", "바탕화면 배치 스냅샷",
                "바탕화면 아이콘 {0}개의 정확한 좌표와 순서를 저장했습니다! 종료·강제 종료 시 그대로 복원합니다.",
                "현재 보이는 아이콘 {0}개를 기록했습니다 ({1}개는 컨베이어에 보관 중). 전체 보정은 복원 → 정렬 → 다시 기록 순으로 진행하세요.",
                "보이는 바탕화면 아이콘이 없습니다. 먼저 복원 후 정렬하고 다시 눌러주세요.",
                "강제 종료 복원 감시기",
                "0% CPU 커널 대기 모드로 작업 관리자에서 강제 종료해도 원래 위치와 아이콘을 자동 복원합니다");

            PutV151(all["es"],
                "Material de vidrio", "Vidrio esmerilado", "Vidrio líquido (Cristal)",
                "Material de vidrio (Esmerilado / Líquido)", "Material activo",
                "El vidrio líquido ofrece refracción cristalina, borde Fresnel, brillo superior curvo, sutil prisma y destello al cursor (duerme en reposo).",
                "📌 Guardar diseño actual del escritorio", "📌 Guardar diseño del escritorio", "Diseño del escritorio",
                "¡Guardadas las posiciones exactas de {0} iconos del escritorio!",
                "Guardados {0} iconos visibles ({1} ocultos siguen protegidos). Para recalibrar todos, restáuralos, ordénalos y guarda de nuevo.",
                "No se detectaron iconos visibles en el escritorio.",
                "Vigilante de restauración al forzar cierre",
                "Proceso de 0% CPU que restaura iconos y orden incluso si se cierra desde el Administrador de tareas");

            PutV151(all["fr"],
                "Matériau verre", "Verre dépoli", "Verre liquide (Cristal)",
                "Matériau verre (Dépoli / Liquide)", "Matériau actif",
                "Verre liquide cristallin avec bord Fresnel, reflet courbe supérieur, prisme discret et reflet suivant le curseur (veille au repos).",
                "📌 Mémoriser la disposition du bureau", "📌 Mémoriser le bureau", "Instantané du bureau",
                "Positions exactes de {0} icônes du bureau enregistrées !",
                "{0} icônes visibles enregistrées ({1} masquées conservées). Restaurez-les et rangez-les pour tout recalibrer.",
                "Aucune icône visible détectée sur le bureau.",
                "Garde de restauration (arrêt forcé)",
                "Attente noyau 0% CPU restaurant les raccourcis même si fermé via le Gestionnaire des tâches");

            PutV151(all["de"],
                "Glasmaterial", "Milchglas", "Flüssigglas (Kristall)",
                "Glasmaterial (Milchglas / Flüssigglas)", "Aktives Material",
                "Hochklares Flüssigglas mit Fresnel-Rand, gewölbtem Glanzbogen, dezentem Prisma und Maus-Lichtreflex (schläft im Leerlauf).",
                "📌 Desktop-Layout speichern", "📌 Desktop-Layout speichern", "Desktop-Layout-Schnappschuss",
                "Exakte Positionen von {0} Desktop-Symbolen gespeichert!",
                "{0} sichtbare Symbole gespeichert ({1} versteckte bleiben erhalten).",
                "Keine sichtbaren Desktop-Symbole gefunden.",
                "Wächter für Task-Manager-Abbruch",
                "0%-CPU-Kernel-Wächter stellt Symbole und Reihenfolge selbst bei erzwungenem Beenden wieder her");

            PutV151(all["ru"],
                "Материал стекла", "Матовое стекло", "Жидкое стекло (Кристалл)",
                "Материал стекла (Матовое / Жидкое)", "Текущий материал",
                "Прозрачное жидкое стекло с кромкой Френеля, верхним бликом, лёгкой призмой и бликом за курсором (засыпает в простое).",
                "📌 Запомнить раскладку рабочего стола", "📌 Запомнить рабочий стол", "Снимок рабочего стола",
                "Точные координаты {0} значков сохранены!",
                "Сохранено {0} видимых значков ({1} скрытых в панели сохранены отдельно).",
                "Видимые значки рабочего стола не найдены.",
                "Защита при принудительном закрытии",
                "Сторож ядра (0% CPU) восстановит ярлыки и их иконки даже после снятия задачи в Диспетчере");

            PutV151(all["pt"],
                "Material de vidro", "Vidro fosco", "Vidro líquido (Cristal)",
                "Material de vidro (Fosco / Líquido)", "Material ativo",
                "Vidro líquido cristalino com borda Fresnel, brilho curvo, prisma sutil e reflexo seguindo o cursor (hiberna em repouso).",
                "📌 Salvar layout atual da área de trabalho", "📌 Salvar layout do desktop", "Layout da área de trabalho",
                "Posições exatas de {0} ícones salvas com sucesso!",
                "{0} ícones visíveis salvos ({1} ocultos continuam preservados).",
                "Nenhum ícone visível encontrado na área de trabalho.",
                "Guarda de restauração (fechamento forçado)",
                "Espera de kernel 0% CPU que restaura atalhos e ícones mesmo se encerrado no Gerenciador de Tarefas");

            PutV151(all["it"],
                "Materiale vetro", "Vetro satinato", "Vetro liquido (Cristallo)",
                "Materiale vetro (Satinato / Liquido)", "Materiale attivo",
                "Vetro liquido cristallino con bordo Fresnel, riflesso curvo, prisma discreto e bagliore al cursore (in pausa se inattivo).",
                "📌 Salva disposizione desktop", "📌 Salva layout desktop", "Snapshot desktop",
                "Salvate le coordinate esatte di {0} icone del desktop!",
                "Salvate {0} icone visibili ({1} nascoste restano protette).",
                "Nessuna icona visibile trovata sul desktop.",
                "Watchdog ripristino chiusura forzata",
                "Guardia kernel 0% CPU che ripristina icone e ordine anche se terminato dal Task Manager");

            PutV151(all["vi"],
                "Chất liệu kính", "Kính mờ (Frosted)", "Kính lỏng (Liquid Glass)",
                "Chất liệu kính (Kính mờ / Kính lỏng)", "Chất liệu hiện tại",
                "Kính lỏng pha lê trong suốt với viền Fresnel, ánh phản chiếu cong, tán sắc lăng kính nhẹ và tia sáng theo chuột (tự ngủ khi rảnh).",
                "📌 Lưu bố cục Desktop hiện tại", "📌 Lưu bố cục Desktop", "Ảnh chụp bố cục Desktop",
                "Đã lưu chính xác tọa độ và thứ tự của {0} biểu tượng Desktop!",
                "Đã lưu {0} biểu tượng đang hiện ({1} lối tắt đang thu gọn vẫn được giữ nguyên).",
                "Không tìm thấy biểu tượng nào trên Desktop.",
                "Bảo vệ khôi phục khi buộc đóng",
                "Tiến trình chờ kernel 0% CPU tự động khôi phục lối tắt và làm mới icon ngay cả khi đóng bằng Task Manager");
        }

        private static void PutV152(
            Dictionary<string, string> dict,
            string borderSideless,
            string blendSliderSideless,
            string dockHideNames,
            string dockHideNamesTitle,
            string dockHideNamesDesc)
        {
            dict["border_sideless"] = borderSideless;
            dict["blend_slider_sideless"] = blendSliderSideless;
            dict["dock_hide_names"] = dockHideNames;
            dict["dock_hide_names_title"] = dockHideNamesTitle;
            dict["dock_hide_names_desc"] = dockHideNamesDesc;
        }

        private static void ApplyV152Strings(Dictionary<string, Dictionary<string, string>> all)
        {
            PutV152(all["zh-CN"],
                "无侧边（双平行玻璃面）",
                "左右两端淡出融合度（无侧边光带）",
                "隐藏应用名称（仅保留图标）",
                "隐藏应用名称，只保留纯图标",
                "同步隐藏所属九宫格弹窗的应用名，图标自动微放大居中并收窄高度，悬停仍显示完整名称");

            PutV152(all["zh-TW"],
                "無側邊（雙平行玻璃面）",
                "左右兩端淡出融合度（無側邊光帶）",
                "隱藏應用程式名稱（僅保留圖示）",
                "隱藏應用程式名稱，只保留純圖示",
                "同步隱藏所屬九宮格彈窗的名稱，圖示自動微放大置中並收窄高度，懸停仍顯示完整名稱");

            PutV152(all["en"],
                "Sideless (Top & Bottom Rails)",
                "Left/Right Fade Width (Sideless Ribbon)",
                "Hide App Names (Icons Only)",
                "Hide App Names (Icons Only)",
                "Syncs with its 9-dot popup: slightly enlarges & centers icons, trims dock height, keeps full hover tooltip");

            PutV152(all["ja"],
                "サイドレス（上下平行ガラス）",
                "左右フェード幅（サイドレス帯）",
                "アプリ名を隠す（アイコンのみ）",
                "アプリ名を非表示にしてアイコンのみ表示",
                "9ドット一覧にも連動し、アイコンを少し大きく中央配置して高さをスリム化（ホバーで名前表示）");

            PutV152(all["ko"],
                "사이드리스 (상하 평행 유리)",
                "좌우 끝 페이드 너비 (사이드리스)",
                "앱 이름 숨기기 (아이콘만)",
                "앱 이름 숨기고 아이콘만 표시",
                "9점 팝업에도 자동 동기화되며 아이콘을 살짝 키워 중앙 정렬하고 높이를 줄입니다 (호버 시 이름 표시)");

            PutV152(all["es"],
                "Sin laterales (Rieles paralelos)",
                "Desvanecimiento izq./der. (Sin laterales)",
                "Ocultar nombres (Solo iconos)",
                "Ocultar nombres de apps (Solo iconos)",
                "Sincronizado con el panel 3×3: iconos centrados más grandes, barra compacta y nombre al pasar el cursor");

            PutV152(all["fr"],
                "Sans côtés (Rails parallèles)",
                "Fondu gauche/droite (Sans côtés)",
                "Masquer les noms (Icônes seules)",
                "Masquer les noms d'apps (Icônes seules)",
                "Synchronisé avec la grille 3×3 : icônes agrandies et centrées, barre plus fine, nom affiché au survol");

            PutV152(all["de"],
                "Ohne Seiten (Parallele Kanten)",
                "Verlauf links/rechts (Ohne Seiten)",
                "App-Namen ausblenden (Nur Symbole)",
                "App-Namen ausblenden (Nur Symbole)",
                "Synchron mit dem 3×3-Popup: größere zentrierte Symbole, schlankere Leiste, Name bleibt per Tooltip");

            PutV152(all["ru"],
                "Без боков (Параллельные грани)",
                "Затухание по краям (Без боков)",
                "Скрыть подписи (Только значки)",
                "Скрыть названия (Только значки)",
                "Синхронизируется с сеткой 3×3: значки крупнее по центру, компактная высота, имя в подсказке");

            PutV152(all["pt"],
                "Sem laterais (Bordas paralelas)",
                "Suavização esq./dir. (Sem laterais)",
                "Ocultar nomes (Só ícones)",
                "Ocultar nomes dos apps (Só ícones)",
                "Sincroniza com a grade 3×3: ícones maiores centralizados, barra mais baixa e nome ao passar o mouse");

            PutV152(all["it"],
                "Senza lati (Bordi paralleli)",
                "Sfumatura sx/dx (Senza lati)",
                "Nascondi nomi (Solo icone)",
                "Nascondi nomi app (Solo icone)",
                "Sincronizzato con la griglia 3×3: icone più grandi centrate, barra compatta e nome al passaggio");

            PutV152(all["vi"],
                "Không viền bên (2 cạnh song song)",
                "Độ mờ dần trái/phải (Không viền bên)",
                "Ẩn tên ứng dụng (Chỉ icon)",
                "Ẩn tên ứng dụng, chỉ giữ biểu tượng",
                "Đồng bộ với cửa sổ lưới 3×3: phóng nhẹ và căn giữa icon, gọn chiều cao, di chuột vẫn hiện tên đầy đủ");
        }

        private static void PutV153(
            Dictionary<string, string> dict,
            string dockAllApps,
            string borderLace,
            string borderLaceMenu,
            string borderLaceColor,
            string borderLaceAuto,
            string laceScallop,
            string laceVine,
            string laceCloud,
            string laceStarlight,
            string lacePetal,
            string laceCyber,
            string festEasterTip,
            string popupAppCount,
            string pagedWheelTip)
        {
            dict["dock_all_apps"] = dockAllApps;
            dict["border_lace"] = borderLace;
            dict["border_lace_menu"] = borderLaceMenu;
            dict["border_lace_color"] = borderLaceColor;
            dict["border_lace_auto_color"] = borderLaceAuto;
            dict["lace_scallop"] = laceScallop;
            dict["lace_vine"] = laceVine;
            dict["lace_cloud"] = laceCloud;
            dict["lace_starlight"] = laceStarlight;
            dict["lace_petal"] = lacePetal;
            dict["lace_cyber"] = laceCyber;
            dict["fest_easter_tip"] = festEasterTip;
            dict["popup_app_count"] = popupAppCount;
            dict["paged_wheel_tip"] = pagedWheelTip;
        }

        private static void ApplyV153Strings(Dictionary<string, Dictionary<string, string>> all)
        {
            PutV153(all["zh-CN"],
                "全部", "花边装饰描边", "花边样式", "自定义花边颜色...", "恢复自动珠光色",
                "法式蕾丝波浪", "欧式雕花藤蔓", "东方古风回纹", "星月星尘花边", "樱花花瓣花边", "赛博切角光纹",
                "点击触发节日小彩蛋 ✨", "{0} 个应用", "滚动鼠标滚轮循环翻页（单击切下一页）");

            PutV153(all["zh-TW"],
                "全部", "花邊裝飾描邊", "花邊樣式", "自訂花邊顏色...", "恢復自動珠光色",
                "法式蕾絲波浪", "歐式雕花藤蔓", "東方古風回紋", "星月星塵花邊", "櫻花花瓣花邊", "賽博切角光紋",
                "點擊觸發節日小彩蛋 ✨", "{0} 個應用", "捲動滑鼠滾輪循環翻頁（單擊切下一頁）");

            PutV153(all["en"],
                "All", "Decorative Lace", "Lace Pattern", "Custom Lace Color...", "Auto Pearl Tint",
                "French Scallop", "Botanical Vine", "Oriental Cloud", "Celestial Star", "Sakura Petal", "Cyber Brackets",
                "Click for festival surprise ✨", "{0} apps", "Scroll mouse wheel to cycle pages (click for next)");

            PutV153(all["ja"],
                "すべて", "装飾レース枠", "レース模様", "レース色を変更...", "自動パール色",
                "フレンチレース", "ボタニカル蔓", "東洋雲紋", "星月スターダスト", "桜花びら", "サイバー角枠",
                "クリックで季節のイースターエッグ ✨", "{0} 個のアプリ", "マウスホイールで循環ページ切替（クリックで次へ）");

            PutV153(all["ko"],
                "전체", "레이스 장식 테두리", "레이스 패턴", "레이스 색상...", "자동 펄 톤",
                "프렌치 스캘럽", "유럽 덩굴", "동양 구름문", "별달 스타더스트", "벚꽃 잎", "사이버 브래킷",
                "클릭하면 축제 이스터에그 ✨", "{0}개 앱", "마우스 휠로 페이지 순환 (클릭 시 다음 페이지)");

            PutV153(all["es"],
                "Todo", "Encaje decorativo", "Estilo de encaje", "Color de encaje...", "Tono perla auto",
                "Encaje francés", "Vid botánica", "Nube oriental", "Luz estelar", "Pétalo sakura", "Borde cyber",
                "Clic para sorpresa festiva ✨", "{0} apps", "Usa la rueda del ratón para cambiar de página");

            PutV153(all["fr"],
                "Tout", "Dentelle décorative", "Motif dentelle", "Couleur dentelle...", "Teinte perle auto",
                "Feston français", "Liane botanique", "Nuage oriental", "Étoile & lune", "Pétale sakura", "Angles cyber",
                "Cliquez pour une surprise ✨", "{0} apps", "Molette pour tourner les pages (clic : suivante)");

            PutV153(all["de"],
                "Alle", "Spitzen-Rahmen", "Spitzenmuster", "Spitzenfarbe...", "Auto-Perlmutt",
                "Muschelspitze", "Rankenmuster", "Wolkenband", "Sternenlicht", "Kirschblüte", "Cyber-Ecken",
                "Klicken für Festtags-Überraschung ✨", "{0} Apps", "Mausrad zum Blättern (Klick für nächste Seite)");

            PutV153(all["ru"],
                "Все", "Ажурная рамка", "Узор кружева", "Цвет кружева...", "Авто-жемчуг",
                "Франц. кружево", "Лоза и листья", "Восточн. узор", "Звёзды и луна", "Лепестки сакуры", "Кибер-уголки",
                "Нажмите для сюрприза ✨", "{0} прил.", "Листайте страницы колесом мыши (клик — далее)");

            PutV153(all["pt"],
                "Tudo", "Renda decorativa", "Estilo de renda", "Cor da renda...", "Tom pérola auto",
                "Renda francesa", "Ramo botânico", "Nuvem oriental", "Luz estelar", "Pétala sakura", "Cantos cyber",
                "Clique para surpresa festiva ✨", "{0} apps", "Use a roda do mouse para trocar de página");

            PutV153(all["it"],
                "Tutte", "Merletto decorativo", "Motivo merletto", "Colore merletto...", "Tinta perla auto",
                "Merletto francese", "Tralcio floreale", "Nuvola orientale", "Stelle e luna", "Petali sakura", "Angoli cyber",
                "Clicca per sorpresa festiva ✨", "{0} app", "Scorri con la rotellina per cambiare pagina");

            PutV153(all["vi"],
                "Tất cả", "Viền ren trang trí", "Kiểu viền ren", "Màu viền ren...", "Tự động ánh ngọc",
                "Ren sò Pháp", "Dây leo cổ điển", "Mây hồi văn", "Sao trăng lấp lánh", "Cánh hoa anh đào", "Góc cắt cyber",
                "Bấm để mở bất ngờ lễ hội ✨", "{0} ứng dụng", "Lăn chuột để chuyển trang vòng lặp (bấm trang sau)");
        }

        private static void ApplyV160Strings(Dictionary<string, Dictionary<string, string>> all)
        {
            Dictionary<string, string> cn = all["zh-CN"];
            Dictionary<string, string> tw = all["zh-TW"];
            Dictionary<string, string> en = all["en"];

            // Clean bug-fix & safety dialog strings + auto-updater missing SHA-256 rejection
            cn["restore_suffix"] = "还原";
            tw["restore_suffix"] = "還原";
            en["restore_suffix"] = "Restored";

            cn["msg_warn_title"] = "提示";
            tw["msg_warn_title"] = "提示";
            en["msg_warn_title"] = "Notice";

            cn["msg_no_new_shortcuts"] = "当前桌面上没有找到新的应用快捷方式（.lnk / .url）。";
            tw["msg_no_new_shortcuts"] = "目前桌面上沒有找到新的應用程式捷徑（.lnk / .url）。";
            en["msg_no_new_shortcuts"] = "No new desktop shortcuts (.lnk / .url) were found.";

            cn["msg_pick_shortcuts_title"] = "选择桌面快捷方式";
            tw["msg_pick_shortcuts_title"] = "選擇桌面捷徑";
            en["msg_pick_shortcuts_title"] = "Select Desktop Shortcuts";

            cn["restore_fail_keep_msg"] = "未能将「{0}」安全还原到桌面，为避免快捷方式丢失已保留该记录。\n\n请检查源文件或桌面写入权限后重试。";
            tw["restore_fail_keep_msg"] = "未能將「{0}」安全還原到桌面，為避免捷徑遺失已保留該記錄。\n\n請檢查來源檔案或桌面寫入權限後重試。";
            en["restore_fail_keep_msg"] = "Could not safely restore \"{0}\" to the Desktop. The entry has been kept to prevent losing your shortcut.\n\nPlease check the source file or Desktop write permissions and try again.";

            cn["restore_fail_delete_dock"] = "有 {0} 个已收纳的桌面快捷方式还原失败。为防止数据丢失，已取消删除此传送带并保留未还原项目。";
            tw["restore_fail_delete_dock"] = "有 {0} 個已收納的桌面捷徑還原失敗。為防止資料遺失，已取消刪除此傳送帶並保留未還原項目。";
            en["restore_fail_delete_dock"] = "{0} managed desktop shortcut(s) failed to restore. Deleting this conveyor was cancelled to prevent losing shortcuts.";

            cn["upd_status_hash_missing"] = "未找到匹配的官方 SHA-256 校验值，已出于安全取消自动更新（请前往 GitHub 手动核验下载）。";
            tw["upd_status_hash_missing"] = "找不到相符的官方 SHA-256 校驗值，已出於安全取消自動更新（請前往 GitHub 手動核驗下載）。";
            en["upd_status_hash_missing"] = "Official SHA-256 checksum not found for this asset. Automatic update aborted for safety — please download manually from GitHub.";

            // Clean emoji-free button copy (linear vector icons supplied by UI)
            cn["layout_capture_btn"] = "记录当前桌面布局";
            tw["layout_capture_btn"] = "記錄目前桌面配置";
            en["layout_capture_btn"] = "Save Current Desktop Layout";
            cn["upd_btn_check"] = "立即检查更新";
            tw["upd_btn_check"] = "立即檢查更新";
            en["upd_btn_check"] = "Check for Updates";
            cn["perf_smooth_title"] = "低功耗 / 流畅模式（核显与笔记本推荐）";
            tw["perf_smooth_title"] = "低功耗 / 流暢模式（內顯與筆電推薦）";
            en["perf_smooth_title"] = "Low-Power / Smooth Mode (Recommended for iGPU)";
            cn["perf_smooth_desc"] = "关闭实时 DWM 模糊、动态水波与持续节日粒子动画循环，静止时真正 0 FPS 休眠，大幅降低 CPU/GPU 占用";
            tw["perf_smooth_desc"] = "關閉即時 DWM 模糊、動態水波與持續節日粒子動畫迴圈，靜止時真正 0 FPS 休眠，大幅降低 CPU/GPU 佔用";
            en["perf_smooth_desc"] = "Disables live DWM blur, water ripple slices, and continuous festival animation loops for true 0 FPS idle sleep.";

            // Settings Center live mini-conveyor preview strip
            cn["set_preview_label"] = "实时预览";
            tw["set_preview_label"] = "即時預覽";
            en["set_preview_label"] = "LIVE PREVIEW";
            cn["set_preview_icons_only"] = "纯图标";
            tw["set_preview_icons_only"] = "純圖示";
            en["set_preview_icons_only"] = "Icons Only";
            cn["set_preview_with_names"] = "含名称";
            tw["set_preview_with_names"] = "含名稱";
            en["set_preview_with_names"] = "With Labels";
            cn["set_preview_refl_on"] = "倒影开";
            tw["set_preview_refl_on"] = "倒影開";
            en["set_preview_refl_on"] = "Reflection";
            cn["set_preview_rec_btn"] = "一键套用极简液态推荐";
            tw["set_preview_rec_btn"] = "一鍵套用極簡液態推薦";
            en["set_preview_rec_btn"] = "Apply Minimal Liquid Preset";
            cn["set_preview_rec_desc"] = "淡紫液态玻璃 · 27% 不透明度 · 23px 圆角 · 纯图标 · 无倒影 · 关闭日常花边与装饰";
            tw["set_preview_rec_desc"] = "淡紫液態玻璃 · 27% 不透明度 · 23px 圓角 · 純圖示 · 無倒影 · 關閉日常花邊與裝飾";
            en["set_preview_rec_desc"] = "Lavender Liquid Glass · 27% opacity · 23px radius · icons only · no reflection · clean everyday rim";
            cn["set_preview_radius"] = "圆角 {0}px";
            tw["set_preview_radius"] = "圓角 {0}px";
            en["set_preview_radius"] = "R {0}px";
            cn["set_brand_title"] = "琉璃桌面";
            tw["set_brand_title"] = "琉璃桌面";
            en["set_brand_title"] = "GlassDesk";

            // Settings Page 0: Appearance
            cn["set_app_scope_card"] = "配色目标与多组件联动";
            tw["set_app_scope_card"] = "配色目標與多元件連動";
            en["set_app_scope_card"] = "Target Scope & Sync";
            cn["set_app_target_global"] = "全局统一主题";
            tw["set_app_target_global"] = "全域統一主題";
            en["set_app_target_global"] = "Global Theme";
            cn["set_app_target_box"] = "文件收纳箱独立样式";
            tw["set_app_target_box"] = "檔案收納箱獨立樣式";
            en["set_app_target_box"] = "File Box Style";
            cn["set_app_editing_label"] = "当前编辑的外观对象";
            tw["set_app_editing_label"] = "目前編輯的外觀對象";
            en["set_app_editing_label"] = "Editing Target";
            cn["set_app_custom_dock_title"] = "为「{0}」启用独立自定义样式";
            tw["set_app_custom_dock_title"] = "為「{0}」啟用獨立自訂樣式";
            en["set_app_custom_dock_title"] = "Use custom style for \"{0}\"";
            cn["set_app_custom_dock_desc"] = "关闭后该传送带将恢复跟随全局主题与节日氛围";
            tw["set_app_custom_dock_desc"] = "關閉後該傳送帶將恢復跟隨全域主題與節日氛圍";
            en["set_app_custom_dock_desc"] = "When off, this conveyor follows the global theme and festival palette.";
            cn["set_app_sync_box_title"] = "文件收纳箱同步跟随全局主题";
            tw["set_app_sync_box_title"] = "檔案收納箱同步跟隨全域主題";
            en["set_app_sync_box_title"] = "Sync File Box with global theme";
            cn["set_app_sync_box_desc"] = "未启用独立样式的传送带始终自动跟随全局主题";
            tw["set_app_sync_box_desc"] = "未啟用獨立樣式的傳送帶始終自動跟隨全域主題";
            en["set_app_sync_box_desc"] = "Conveyors without a custom style always follow the global theme.";
            cn["sync_taskbar"] = "同时联动 Windows 底部任务栏样式";
            tw["sync_taskbar"] = "同時聯動 Windows 底部工作列樣式";
            en["sync_taskbar"] = "Sync Windows Taskbar Style";
            cn["set_app_sync_tb_title"] = "同步 Windows 底部任务栏样式";
            tw["set_app_sync_tb_title"] = "同步 Windows 底部工作列樣式";
            en["set_app_sync_tb_title"] = "Sync Windows Taskbar Style";
            cn["set_app_sync_tb_desc"] = "跟随全局配色、材质、透明度与节日氛围自动同步底部任务栏";
            tw["set_app_sync_tb_desc"] = "跟隨全域配色、材質、透明度與節日氛圍自動同步底部工作列";
            en["set_app_sync_tb_desc"] = "Automatically syncs your bottom taskbar with the active tint, material, opacity, and festival theme.";
            cn["set_app_sync_tb_desc_ttb"] = "当前引擎：TranslucentTB（全透明 / 液态高斯模糊 / 亚克力磨砂 + 顶线实时同步）";
            tw["set_app_sync_tb_desc_ttb"] = "目前引擎：TranslucentTB（全透明 / 液態高斯模糊 / 壓克力磨砂 + 頂線即時同步）";
            en["set_app_sync_tb_desc_ttb"] = "Active engine: TranslucentTB (live clear / liquid blur / frosted acrylic & top-line sync).";
            cn["set_app_sync_tb_desc_win10"] = "当前引擎：Windows 原生亚克力 / 液态玻璃（零依赖，退出自动还原）";
            tw["set_app_sync_tb_desc_win10"] = "目前引擎：Windows 原生壓克力 / 液態玻璃（零依賴，退出自動還原）";
            en["set_app_sync_tb_desc_win10"] = "Active engine: Native Windows acrylic / liquid glass (zero dependencies, auto-restores on exit).";
            cn["set_app_sync_tb_desc_win11"] = "当前引擎：Windows 11 原生亚克力任务栏染色（保持应用浅/深色不变，退出自动还原）";
            tw["set_app_sync_tb_desc_win11"] = "目前引擎：Windows 11 原生壓克力工作列染色（保持應用淺/深色不變，退出自動還原）";
            en["set_app_sync_tb_desc_win11"] = "Active engine: Native Windows 11 acrylic taskbar tint (keeps app light/dark mode, auto-restores on exit).";
            cn["set_app_sync_tb_desc_ttb_stopped"] = "检测到 TranslucentTB 未运行：已回退 Windows 11 原生染色，并同步更新其配置文件";
            tw["set_app_sync_tb_desc_ttb_stopped"] = "偵測到 TranslucentTB 未執行：已回退 Windows 11 原生染色，並同步更新其設定檔";
            en["set_app_sync_tb_desc_ttb_stopped"] = "TranslucentTB is installed but stopped: using native Win11 tint while keeping its config in sync.";
            cn["set_app_get_ttb_btn"] = "可选：安装 TranslucentTB（解锁 0% 全透明 / 液态模糊）";
            tw["set_app_get_ttb_btn"] = "可選：安裝 TranslucentTB（解鎖 0% 全透明 / 液態模糊）";
            en["set_app_get_ttb_btn"] = "Optional: Get TranslucentTB (0% clear & liquid blur)";
            cn["set_app_rec_card"] = "推荐极简风格（做减法 · 纯粹玻璃）";
            tw["set_app_rec_card"] = "推薦極簡風格（做減法 · 純粹玻璃）";
            en["set_app_rec_card"] = "Recommended Minimal Preset";
            cn["set_app_color_card"] = "玻璃主题色（节日开启时节日色优先）";
            tw["set_app_color_card"] = "玻璃主題色（節日開啟時節日色優先）";
            en["set_app_color_card"] = "Glass Tint Color (overridden when Festival mode is on)";
            cn["set_app_color_picker_btn"] = "打开实时自定义调色盘...";
            tw["set_app_color_picker_btn"] = "開啟即時自訂調色盤...";
            en["set_app_color_picker_btn"] = "Open Live Color Picker...";
            cn["set_app_opacity_card"] = "玻璃不透明度（0% 完全透明 ~ 100% 浓郁玻璃）";
            tw["set_app_opacity_card"] = "玻璃不透明度（0% 完全透明 ~ 100% 濃郁玻璃）";
            en["set_app_opacity_card"] = "Glass Opacity (0% Clear ~ 100% Rich)";
            cn["set_app_opacity_label"] = "当前不透明度";
            tw["set_app_opacity_label"] = "目前不透明度";
            en["set_app_opacity_label"] = "Current Opacity";
            cn["set_app_border_card"] = "描边样式、花边装饰与边缘融合";
            tw["set_app_border_card"] = "描邊樣式、花邊裝飾與邊緣融合";
            en["set_app_border_card"] = "Border Style, Decorative Lace & Edge Fade";
            cn["set_app_border_label"] = "描边模式";
            tw["set_app_border_label"] = "描邊模式";
            en["set_app_border_label"] = "Border Mode";
            cn["set_app_border_normal"] = "正常细描边";
            tw["set_app_border_normal"] = "正常細描邊";
            en["set_app_border_normal"] = "Thin Hairline";
            cn["set_app_border_custom"] = "自定义彩色描边";
            tw["set_app_border_custom"] = "自訂彩色描邊";
            en["set_app_border_custom"] = "Custom Color";
            cn["set_app_border_feather"] = "雾化无边框融合";
            tw["set_app_border_feather"] = "霧化無邊框融合";
            en["set_app_border_feather"] = "Feathered Fade";
            cn["set_app_border_pick_btn"] = "选择自定义描边颜色...";
            tw["set_app_border_pick_btn"] = "選擇自訂描邊顏色...";
            en["set_app_border_pick_btn"] = "Pick Border Color...";
            cn["set_app_feather_label"] = "雾化边缘融合度（拖动自动切换雾化预览）";
            tw["set_app_feather_label"] = "霧化邊緣融合度（拖曳自動切換霧化預覽）";
            en["set_app_feather_label"] = "Feather Edge Blend (switches to feathered preview)";

            // Settings Page 1: Conveyor Dock
            cn["set_dock_mgr_card"] = "多传送带管理（当前共 {0} 条 · 最少保留 1 条）";
            tw["set_dock_mgr_card"] = "多傳送帶管理（目前共 {0} 條 · 最少保留 1 條）";
            en["set_dock_mgr_card"] = "Conveyors ({0} active · at least 1 required)";
            cn["set_dock_select_label"] = "选择要配置的传送带";
            tw["set_dock_select_label"] = "選擇要設定的傳送帶";
            en["set_dock_select_label"] = "Active Conveyor";
            cn["set_dock_fallback_name"] = "传送带 {0}";
            tw["set_dock_fallback_name"] = "傳送帶 {0}";
            en["set_dock_fallback_name"] = "Conveyor {0}";
            cn["set_dock_new_btn"] = "新建传送带...";
            tw["set_dock_new_btn"] = "新增傳送帶...";
            en["set_dock_new_btn"] = "New Conveyor...";
            cn["set_dock_rename_btn"] = "重命名「{0}」...";
            tw["set_dock_rename_btn"] = "重新命名「{0}」...";
            en["set_dock_rename_btn"] = "Rename \"{0}\"...";
            cn["set_dock_delete_btn"] = "删除此传送带";
            tw["set_dock_delete_btn"] = "刪除此傳送帶";
            en["set_dock_delete_btn"] = "Delete Conveyor";
            cn["set_dock_badge_title"] = "显示左上角名称标签";
            tw["set_dock_badge_title"] = "顯示左上角名稱標籤";
            en["set_dock_badge_title"] = "Show top-left nameplate badge";
            cn["set_dock_badge_desc"] = "在传送带左上角显示极简名牌（双击名牌也可直接重命名）";
            tw["set_dock_badge_desc"] = "在傳送帶左上角顯示極簡名牌（雙擊名牌也可直接重新命名）";
            en["set_dock_badge_desc"] = "Displays a compact nameplate pill (double-click to rename).";
            cn["set_dock_custom_title"] = "使用独立自定义样式";
            tw["set_dock_custom_title"] = "使用獨立自訂樣式";
            en["set_dock_custom_title"] = "Use independent custom style";
            cn["set_dock_custom_desc"] = "开启后此传送带可单独设置颜色、透明度与描边，不跟随全局主题";
            tw["set_dock_custom_desc"] = "開啟後此傳送帶可單獨設定顏色、透明度與描邊，不跟隨全域主題";
            en["set_dock_custom_desc"] = "Customize tint, opacity, and border independently from the global theme.";
            cn["set_dock_edit_style_btn"] = "前往定制「{0}」专属外观...";
            tw["set_dock_edit_style_btn"] = "前往客製「{0}」專屬外觀...";
            en["set_dock_edit_style_btn"] = "Customize \"{0}\" Appearance...";
            cn["set_dock_basic_card"] = "显示与窗口行为（{0}）";
            tw["set_dock_basic_card"] = "顯示與視窗行為（{0}）";
            en["set_dock_basic_card"] = "Display & Window Behavior ({0})";
            cn["set_dock_vis_title"] = "显示此传送带";
            tw["set_dock_vis_title"] = "顯示此傳送帶";
            en["set_dock_vis_title"] = "Show this conveyor";
            cn["set_dock_vis_desc"] = "关闭后可随时从系统托盘或设置中心重新开启";
            tw["set_dock_vis_desc"] = "關閉後可隨時從系統匣或設定中心重新開啟";
            en["set_dock_vis_desc"] = "Re-enable anytime from the system tray or Settings Center.";
            cn["set_display_mode"] = "显示模式";
            tw["set_display_mode"] = "顯示模式";
            en["set_display_mode"] = "Display Mode";
            cn["set_dock_mode_float"] = "桌面自由悬浮";
            tw["set_dock_mode_float"] = "桌面自由懸浮";
            en["set_dock_mode_float"] = "Floating on Desktop";
            cn["set_dock_mode_drawer"] = "顶部抽屉模式（悬停弹出）";
            tw["set_dock_mode_drawer"] = "頂部抽屜模式（懸停彈出）";
            en["set_dock_mode_drawer"] = "Top Drawer (Hover Reveal)";
            cn["set_zorder_label"] = "窗口层级";
            tw["set_zorder_label"] = "視窗層級";
            en["set_zorder_label"] = "Window Layer";
            cn["set_zorder_desk"] = "固定在桌面底层";
            tw["set_zorder_desk"] = "固定在桌面底層";
            en["set_zorder_desk"] = "Pinned to Desktop";
            cn["set_zorder_top"] = "始终悬浮置顶";
            tw["set_zorder_top"] = "始終懸浮置頂";
            en["set_zorder_top"] = "Always on Top";
            cn["set_dock_lock_title"] = "锁定传送带位置";
            tw["set_dock_lock_title"] = "鎖定傳送帶位置";
            en["set_dock_lock_title"] = "Lock conveyor position";
            cn["set_dock_lock_desc"] = "防止误拖动改变自由悬浮位置（仍可拖左右边缘调宽度）";
            tw["set_dock_lock_desc"] = "防止誤拖曳改變自由懸浮位置（仍可拖左右邊緣調寬度）";
            en["set_dock_lock_desc"] = "Prevents accidental dragging (left/right edge resize still works).";
            cn["set_dock_scroll_card"] = "滚动、分页与速度";
            tw["set_dock_scroll_card"] = "捲動、分頁與速度";
            en["set_dock_scroll_card"] = "Scrolling, Paging & Speed";
            cn["set_dock_run_mode"] = "运行模式";
            tw["set_dock_run_mode"] = "運行模式";
            en["set_dock_run_mode"] = "Scroll Mode";
            cn["set_dock_run_loop"] = "无限循环滚动";
            tw["set_dock_run_loop"] = "無限循環捲動";
            en["set_dock_run_loop"] = "Continuous Loop";
            cn["set_dock_run_static"] = "静止滚轮浏览";
            tw["set_dock_run_static"] = "靜止滾輪瀏覽";
            en["set_dock_run_static"] = "Static (Wheel Scroll)";
            cn["set_dock_run_paged"] = "循环分页（滚轮翻页）";
            tw["set_dock_run_paged"] = "循環分頁（滾輪翻頁）";
            en["set_dock_run_paged"] = "Cyclic Paged (Wheel)";
            cn["set_dock_pause_title"] = "暂停循环滚动";
            tw["set_dock_pause_title"] = "暫停循環捲動";
            en["set_dock_pause_title"] = "Pause loop scrolling";
            cn["set_dock_pause_desc"] = "保持图标静止，随时恢复流动";
            tw["set_dock_pause_desc"] = "保持圖示靜止，隨時恢復流動";
            en["set_dock_pause_desc"] = "Keep icons still and resume whenever you like.";
            cn["set_dock_speed_label"] = "滚动速度";
            tw["set_dock_speed_label"] = "捲動速度";
            en["set_dock_speed_label"] = "Scroll Speed";
            cn["set_dock_dir_label"] = "流动方向";
            tw["set_dock_dir_label"] = "流動方向";
            en["set_dock_dir_label"] = "Scroll Direction";
            cn["set_dock_dir_left"] = "向左滚动";
            tw["set_dock_dir_left"] = "向左捲動";
            en["set_dock_dir_left"] = "Scroll Left";
            cn["set_dock_dir_right"] = "向右滚动";
            tw["set_dock_dir_right"] = "向右捲動";
            en["set_dock_dir_right"] = "Scroll Right";
            cn["set_dock_visual_card"] = "尺寸、圆角与水面倒影（也可直接拖左/右边缘调宽度）";
            tw["set_dock_visual_card"] = "尺寸、圓角與水面倒影（也可直接拖左/右邊緣調寬度）";
            en["set_dock_visual_card"] = "Size, Corner Radius & Reflection (or drag left/right edges)";
            cn["set_dock_width_label"] = "传送带长度";
            tw["set_dock_width_label"] = "傳送帶長度";
            en["set_dock_width_label"] = "Conveyor Width";
            cn["set_dock_radius_label"] = "圆角半径";
            tw["set_dock_radius_label"] = "圓角半徑";
            en["set_dock_radius_label"] = "Corner Radius";
            cn["set_dock_refl_title"] = "图标水面倒影";
            tw["set_dock_refl_title"] = "圖示水面倒影";
            en["set_dock_refl_title"] = "Water Reflection";
            cn["set_dock_refl_desc"] = "底部生成动态波纹倒影（日常极简默认关闭，可按需开启）";
            tw["set_dock_refl_desc"] = "底部產生動態波紋倒影（日常極簡預設關閉，可按需開啟）";
            en["set_dock_refl_desc"] = "Adds mirror ripple reflections beneath icons (off by default for minimal look).";
            cn["set_dock_refl_quality"] = "倒影画质";
            tw["set_dock_refl_quality"] = "倒影畫質";
            en["set_dock_refl_quality"] = "Reflection Quality";
            cn["set_dock_refl_low"] = "低 · 静态省电";
            tw["set_dock_refl_low"] = "低 · 靜態省電";
            en["set_dock_refl_low"] = "Low · Static";
            cn["set_dock_refl_med"] = "中 · 柔波";
            tw["set_dock_refl_med"] = "中 · 柔波";
            en["set_dock_refl_med"] = "Medium · Soft";
            cn["set_dock_refl_high"] = "高 · 丝滑水波";
            tw["set_dock_refl_high"] = "高 · 絲滑水波";
            en["set_dock_refl_high"] = "High · Ripple";
            cn["set_dock_tools_card"] = "快捷方式收纳与管理工具";
            tw["set_dock_tools_card"] = "捷徑收納與管理工具";
            en["set_dock_tools_card"] = "Desktop Shortcut Management";
            cn["set_dock_autocollect_title"] = "启动自动收纳桌面图标，退出原位还原";
            tw["set_dock_autocollect_title"] = "啟動自動收納桌面圖示，退出原位還原";
            en["set_dock_autocollect_title"] = "Auto-collect desktop shortcuts on launch, restore on exit";
            cn["set_dock_autocollect_desc"] = "还原时绝不覆盖桌面已有同名不同文件，并自动刷新图标缓存";
            tw["set_dock_autocollect_desc"] = "還原時絕不覆蓋桌面已有同名不同檔案，並自動重新整理圖示快取";
            en["set_dock_autocollect_desc"] = "Restores original coordinates safely (never overwrites existing different files) and refreshes icon cache.";
            cn["set_dock_order_btn"] = "管理图标排序...";
            tw["set_dock_order_btn"] = "管理圖示排序...";
            en["set_dock_order_btn"] = "Manage Icon Order...";
            cn["set_dock_wizard_btn"] = "桌面快捷方式导入向导...";
            tw["set_dock_wizard_btn"] = "桌面捷徑匯入精靈...";
            en["set_dock_wizard_btn"] = "Shortcut Import Wizard...";
            cn["set_dock_restore_btn"] = "立即还原桌面图标";
            tw["set_dock_restore_btn"] = "立即還原桌面圖示";
            en["set_dock_restore_btn"] = "Restore Desktop Shortcuts";
            cn["set_dock_center_btn"] = "归位顶部居中";
            tw["set_dock_center_btn"] = "歸位頂部置中";
            en["set_dock_center_btn"] = "Reset to Top Center";

            // Settings Page 2: File Box
            cn["set_box_basic_card"] = "收纳箱显示与侧边栏抽屉";
            tw["set_box_basic_card"] = "收納箱顯示與側邊欄抽屜";
            en["set_box_basic_card"] = "File Box Display & Sidebar Drawer";
            cn["set_box_vis_title"] = "显示文件收纳箱";
            tw["set_box_vis_title"] = "顯示檔案收納箱";
            en["set_box_vis_title"] = "Show File Box";
            cn["set_box_vis_desc"] = "集中管理桌面普通文件与文件夹（不混淆应用快捷方式）";
            tw["set_box_vis_desc"] = "集中管理桌面一般檔案與資料夾（不混淆應用程式捷徑）";
            en["set_box_vis_desc"] = "Organize desktop files and folders separately from app shortcuts.";
            cn["set_box_mode_card"] = "桌面独立卡片";
            tw["set_box_mode_card"] = "桌面獨立卡片";
            en["set_box_mode_card"] = "Floating Card (3×3)";
            cn["set_box_mode_right"] = "右侧边栏抽屉";
            tw["set_box_mode_right"] = "右側邊欄抽屜";
            en["set_box_mode_right"] = "Right Sidebar Drawer";
            cn["set_box_mode_left"] = "左侧边栏抽屉";
            tw["set_box_mode_left"] = "左側邊欄抽屜";
            en["set_box_mode_left"] = "Left Sidebar Drawer";
            cn["set_box_lock_title"] = "锁定卡片位置";
            tw["set_box_lock_title"] = "鎖定卡片位置";
            en["set_box_lock_title"] = "Lock card position";
            cn["set_box_lock_desc"] = "桌面卡片模式下防止误拖动";
            tw["set_box_lock_desc"] = "桌面卡片模式下防止誤拖曳";
            en["set_box_lock_desc"] = "Prevents accidental dragging in floating card mode.";
            cn["set_box_sort_card"] = "文件排序与快捷目录";
            tw["set_box_sort_card"] = "檔案排序與快捷目錄";
            en["set_box_sort_card"] = "Sorting & Storage Folder";
            cn["set_box_sort_label"] = "排序规则";
            tw["set_box_sort_label"] = "排序規則";
            en["set_box_sort_label"] = "Sort By";
            cn["set_box_sort_fr"] = "文件夹优先 · 最新修改";
            tw["set_box_sort_fr"] = "資料夾優先 · 最新修改";
            en["set_box_sort_fr"] = "Folders First · Recent";
            cn["set_box_sort_name"] = "按名称 A→Z";
            tw["set_box_sort_name"] = "按名稱 A→Z";
            en["set_box_sort_name"] = "Name (A–Z)";
            cn["set_box_sort_size"] = "按体积从大到小";
            tw["set_box_sort_size"] = "按體積由大到小";
            en["set_box_sort_size"] = "Size (Largest)";
            cn["set_box_sort_type"] = "按文件类型";
            tw["set_box_sort_type"] = "按檔案類型";
            en["set_box_sort_type"] = "File Type";
            cn["set_box_path_prefix"] = "收纳目录：{0}";
            tw["set_box_path_prefix"] = "收納目錄：{0}";
            en["set_box_path_prefix"] = "Storage folder: {0}";
            cn["set_box_open_dir_btn"] = "打开收纳箱文件夹";
            tw["set_box_open_dir_btn"] = "開啟收納箱資料夾";
            en["set_box_open_dir_btn"] = "Open Storage Folder";
            cn["set_box_snap_btn"] = "归位到右上角";
            tw["set_box_snap_btn"] = "歸位到右上角";
            en["set_box_snap_btn"] = "Snap to Top Right";

            // Settings Page 3: Festivals & Fun
            cn["set_fest_ctrl_card"] = "节日氛围总控（独立配色 · 跟随全局透明度）";
            tw["set_fest_ctrl_card"] = "節日氛圍總控（獨立配色 · 跟隨全域透明度）";
            en["set_fest_ctrl_card"] = "Festival Atmosphere (follows global opacity)";
            cn["set_fest_enable_title"] = "开启节日 / 趣味主题系统";
            tw["set_fest_enable_title"] = "開啟節日 / 趣味主題系統";
            en["set_fest_enable_title"] = "Enable festival & fun decorations";
            cn["set_fest_enable_desc"] = "日常模式默认关闭保持极简，开启后展示可点击 3D 摆件与背景粒子（均位于图标之下）";
            tw["set_fest_enable_desc"] = "日常模式預設關閉保持極簡，開啟後展示可點擊 3D 擺件與背景粒子（均位於圖示之下）";
            en["set_fest_enable_desc"] = "Off by default for a clean desk. Turn on for interactive behind-icon 3D ornaments and particles.";
            cn["set_fest_region_label"] = "日期与地区规则";
            tw["set_fest_region_label"] = "日期與地區規則";
            en["set_fest_region_label"] = "Calendar Region";
            cn["set_fest_reg_auto"] = "自动识别";
            tw["set_fest_reg_auto"] = "自動識別";
            en["set_fest_reg_auto"] = "Auto";
            cn["set_fest_reg_cn"] = "中国大陆";
            tw["set_fest_reg_cn"] = "中國大陸";
            en["set_fest_reg_cn"] = "China (Mainland)";
            cn["set_fest_reg_tw"] = "中国港澳台";
            tw["set_fest_reg_tw"] = "中國港澳台";
            en["set_fest_reg_tw"] = "HK / MO / TW";
            cn["set_fest_reg_jp"] = "日本";
            tw["set_fest_reg_jp"] = "日本";
            en["set_fest_reg_jp"] = "Japan";
            cn["set_fest_reg_kr"] = "韩国";
            tw["set_fest_reg_kr"] = "韓國";
            en["set_fest_reg_kr"] = "Korea";
            cn["set_fest_reg_us"] = "欧美通用";
            tw["set_fest_reg_us"] = "歐美通用";
            en["set_fest_reg_us"] = "Global / US";
            cn["set_fest_pick_card"] = "选择节日与趣味主题（点击即刻切换 · 点击桌面摆件有彩蛋）";
            tw["set_fest_pick_card"] = "選擇節日與趣味主題（點擊即刻切換 · 點擊桌面擺件有彩蛋）";
            en["set_fest_pick_card"] = "Festival & Fun Themes (click any ornament for a surprise)";
            cn["set_fest_tile_auto"] = "智能日历自动切换";
            tw["set_fest_tile_auto"] = "智慧日曆自動切換";
            en["set_fest_tile_auto"] = "Smart Calendar Auto";
            cn["set_fest_tile_christmas"] = "圣诞节 · 雪人姜饼屋";
            tw["set_fest_tile_christmas"] = "聖誕節 · 雪人薑餅屋";
            en["set_fest_tile_christmas"] = "Christmas · Snow & Tree";
            cn["set_fest_tile_spring_festival"] = "春节 · 宫灯宝塔祥龙";
            tw["set_fest_tile_spring_festival"] = "春節 · 宮燈寶塔祥龍";
            en["set_fest_tile_spring_festival"] = "Lunar New Year · Lantern";
            cn["set_fest_tile_new_year"] = "元旦 · 皇冠香槟礼花";
            tw["set_fest_tile_new_year"] = "元旦 · 皇冠香檳禮花";
            en["set_fest_tile_new_year"] = "New Year · Celebration";
            cn["set_fest_tile_valentine"] = "情人节 · 玫瑰爱心熊";
            tw["set_fest_tile_valentine"] = "情人節 · 玫瑰愛心熊";
            en["set_fest_tile_valentine"] = "Valentine · Rose & Heart";
            cn["set_fest_tile_sakura"] = "樱花季 · 樱枝鸟居风铃";
            tw["set_fest_tile_sakura"] = "櫻花季 · 櫻枝鳥居風鈴";
            en["set_fest_tile_sakura"] = "Sakura · Blossom & Chime";
            cn["set_fest_tile_mid_autumn"] = "中秋节 · 满月玉兔莲灯";
            tw["set_fest_tile_mid_autumn"] = "中秋節 · 滿月玉兔蓮燈";
            en["set_fest_tile_mid_autumn"] = "Mid-Autumn · Moon & Rabbit";
            cn["set_fest_tile_halloween"] = "万圣节 · 南瓜黑猫幽灵";
            tw["set_fest_tile_halloween"] = "萬聖節 · 南瓜黑貓幽靈";
            en["set_fest_tile_halloween"] = "Halloween · Pumpkin & Cat";
            cn["set_fest_tile_naiwa"] = "雷霆奶蛙 · 互动原声";
            tw["set_fest_tile_naiwa"] = "雷霆奶蛙 · 互動原聲";
            en["set_fest_tile_naiwa"] = "Thunder Frog · Soundboard";
            cn["set_fest_tile_minecraft"] = "我的世界 · 立体像素";
            tw["set_fest_tile_minecraft"] = "我的世界 · 立體像素";
            en["set_fest_tile_minecraft"] = "Minecraft · Isometric 3D";
            cn["set_fest_audio_card"] = "雷霆奶蛙 · 8 款原声大笑音效包试听";
            tw["set_fest_audio_card"] = "雷霆奶蛙 · 8 款原聲大笑音效包試聽";
            en["set_fest_audio_card"] = "Thunder Frog · 8 Laugh Sound Clips";
            cn["set_fest_audio_rnd_btn"] = "随机触发雷霆奶蛙暴笑";
            tw["set_fest_audio_rnd_btn"] = "隨機觸發雷霆奶蛙暴笑";
            en["set_fest_audio_rnd_btn"] = "Play Random Laugh";
            cn["set_fest_clip_fmt"] = "原声 #{0}";
            tw["set_fest_clip_fmt"] = "原聲 #{0}";
            en["set_fest_clip_fmt"] = "Laugh Clip #{0}";

            // Settings Page 4: General
            cn["set_gen_lang_card"] = "界面语言（实时切换全部菜单与窗口）";
            tw["set_gen_lang_card"] = "介面語言（即時切換全部選單與視窗）";
            en["set_gen_lang_card"] = "Language (updates all windows instantly)";
            cn["set_gen_sys_card"] = "系统启动与重置维护";
            tw["set_gen_sys_card"] = "系統啟動與重設維護";
            en["set_gen_sys_card"] = "Startup & Maintenance";
            cn["set_gen_startup_title"] = "开机自动启动琉璃桌面";
            tw["set_gen_startup_title"] = "開機自動啟動琉璃桌面";
            en["set_gen_startup_title"] = "Launch GlassDesk with Windows";
            cn["set_gen_startup_desc"] = "写入当前用户启动项，登录桌面后静默加载小组件";
            tw["set_gen_startup_desc"] = "寫入目前使用者啟動項，登入桌面後靜默載入小元件";
            en["set_gen_startup_desc"] = "Adds a user startup registry entry to load widgets silently at sign-in.";
            cn["set_gen_reset_pos_btn"] = "全部组件重置位置";
            tw["set_gen_reset_pos_btn"] = "全部元件重設位置";
            en["set_gen_reset_pos_btn"] = "Reset All Positions";
            cn["set_gen_reset_confirm_msg"] = "确定将外观颜色、透明度、描边、节日及显示偏好恢复为极简液态默认值吗？（不会删除你收纳的文件和应用图标）";
            tw["set_gen_reset_confirm_msg"] = "確定將外觀顏色、透明度、描邊、節日及顯示偏好恢復為極簡液態預設值嗎？（不會刪除你收納的檔案和應用程式圖示）";
            en["set_gen_reset_confirm_msg"] = "Reset appearance, opacity, border, festival, and preferences to the minimal Liquid Glass defaults? (Your stored files and shortcuts will NOT be deleted.)";
            cn["set_gen_reset_confirm_title"] = "恢复默认配置";
            tw["set_gen_reset_confirm_title"] = "恢復預設設定";
            en["set_gen_reset_confirm_title"] = "Reset Preferences";
            cn["set_gen_credit"] = "琉璃桌面 GlassDesk {0}  ·  MIT 开源  ·  3D 节日图标致谢 Icons8 (https://icons8.com) 与 Microsoft Fluent Emoji (MIT)";
            tw["set_gen_credit"] = "琉璃桌面 GlassDesk {0}  ·  MIT 開源  ·  3D 節日圖示致謝 Icons8 (https://icons8.com) 與 Microsoft Fluent Emoji (MIT)";
            en["set_gen_credit"] = "GlassDesk {0}  ·  MIT Open Source  ·  3D festival icons by Icons8 (https://icons8.com) & Microsoft Fluent Emoji (MIT)";
            cn["set_gen_credit_tip"] = "点击访问 icons8.com";
            tw["set_gen_credit_tip"] = "點擊造訪 icons8.com";
            en["set_gen_credit_tip"] = "Open icons8.com";

            // Remaining dialogs, tooltips & runtime labels (zero Chinese residue in non-zh)
            cn["msg_tip"] = "提示";
            tw["msg_tip"] = "提示";
            en["msg_tip"] = "Notice";
            cn["msg_error"] = "错误";
            tw["msg_error"] = "錯誤";
            en["msg_error"] = "Error";
            cn["dock_default_name"] = "默认传送带";
            tw["dock_default_name"] = "預設傳送帶";
            en["dock_default_name"] = "Default Conveyor";
            cn["dlg_restore_done_title"] = "还原完成";
            tw["dlg_restore_done_title"] = "還原完成";
            en["dlg_restore_done_title"] = "Restore Complete";
            cn["dlg_restore_done_msg"] = "已将 {0} 个快捷方式还原到桌面原位并刷新图标缓存（若个别历史条目无旧坐标，排好后可点「记录当前桌面布局」锁定）。";
            tw["dlg_restore_done_msg"] = "已將 {0} 個捷徑還原到桌面原位並重新整理圖示快取（若個別歷史項目無舊座標，排好後可點「記錄目前桌面佈局」鎖定）。";
            en["dlg_restore_done_msg"] = "Restored {0} shortcuts back to the Desktop and refreshed icon cache. (For legacy items without saved coordinates, arrange them and click \"Snapshot Layout\".)";
            cn["dlg_restore_none_msg"] = "当前没有需要还原的桌面快捷方式。";
            tw["dlg_restore_none_msg"] = "目前沒有需要還原的桌面捷徑。";
            en["dlg_restore_none_msg"] = "There are no hidden desktop shortcuts to restore.";
            cn["dlg_new_dock_title"] = "新建传送带";
            tw["dlg_new_dock_title"] = "新增傳送帶";
            en["dlg_new_dock_title"] = "New Conveyor";
            cn["dlg_new_dock_prompt"] = "请输入新传送带的名称（例如：办公工具、游戏启动台）：";
            tw["dlg_new_dock_prompt"] = "請輸入新傳送帶的名稱（例如：辦公工具、遊戲啟動台）：";
            en["dlg_new_dock_prompt"] = "Enter a name for the new conveyor (e.g., Work Tools, Games):";
            cn["dlg_rename_dock_title"] = "重命名传送带";
            tw["dlg_rename_dock_title"] = "重新命名傳送帶";
            en["dlg_rename_dock_title"] = "Rename Conveyor";
            cn["dlg_rename_dock_prompt"] = "请输入新的传送带名称：";
            tw["dlg_rename_dock_prompt"] = "請輸入新的傳送帶名稱：";
            en["dlg_rename_dock_prompt"] = "Enter a new conveyor name:";
            cn["dlg_del_dock_min_msg"] = "最少需要保留 1 条默认传送带，无法全部删除。";
            tw["dlg_del_dock_min_msg"] = "最少需要保留 1 條預設傳送帶，無法全部刪除。";
            en["dlg_del_dock_min_msg"] = "At least 1 conveyor must be kept.";
            cn["dlg_del_dock_title"] = "确认删除传送带";
            tw["dlg_del_dock_title"] = "確認刪除傳送帶";
            en["dlg_del_dock_title"] = "Delete Conveyor";
            cn["dlg_del_dock_msg_items"] = "确定删除传送带“{0}”吗？\n\n其中 {1} 个从桌面收纳的快捷方式将自动原位还原回桌面。";
            tw["dlg_del_dock_msg_items"] = "確定刪除傳送帶「{0}」嗎？\n\n其中 {1} 個從桌面收納的捷徑將自動原位還原回桌面。";
            en["dlg_del_dock_msg_items"] = "Delete conveyor \"{0}\"?\n\n{1} collected desktop shortcut(s) will be restored safely to the Desktop first.";
            cn["dlg_del_dock_msg"] = "确定删除传送带“{0}”吗？";
            tw["dlg_del_dock_msg"] = "確定刪除傳送帶「{0}」嗎？";
            en["dlg_del_dock_msg"] = "Delete conveyor \"{0}\"?";
            cn["dlg_shortcut_missing_title"] = "快捷方式已失效";
            tw["dlg_shortcut_missing_title"] = "捷徑已失效";
            en["dlg_shortcut_missing_title"] = "Shortcut Missing";
            cn["dlg_shortcut_missing_msg"] = "找不到目标文件：\n{0}\n\n可右键移除该图标后重新拖入。";
            tw["dlg_shortcut_missing_msg"] = "找不到目標檔案：\n{0}\n\n可右鍵移除該圖示後重新拖入。";
            en["dlg_shortcut_missing_msg"] = "Target file not found:\n{0}\n\nRight-click to remove this icon and drag it in again.";
            cn["dlg_launch_fail_title"] = "启动提示";
            tw["dlg_launch_fail_title"] = "啟動提示";
            en["dlg_launch_fail_title"] = "Launch Error";
            cn["dlg_open_fail_msg"] = "无法打开 {0}：\n{1}";
            tw["dlg_open_fail_msg"] = "無法開啟 {0}：\n{1}";
            en["dlg_open_fail_msg"] = "Unable to open {0}:\n{1}";
            cn["dlg_browse_app_title"] = "选择要添加到传送带的应用或快捷方式";
            tw["dlg_browse_app_title"] = "選擇要新增到傳送帶的應用程式或捷徑";
            en["dlg_browse_app_title"] = "Select apps or shortcuts to add";
            cn["dlg_browse_app_filter"] = "应用与快捷方式 (*.lnk;*.exe;*.url)|*.lnk;*.exe;*.url|所有文件 (*.*)|*.*";
            tw["dlg_browse_app_filter"] = "應用程式與捷徑 (*.lnk;*.exe;*.url)|*.lnk;*.exe;*.url|所有檔案 (*.*)|*.*";
            en["dlg_browse_app_filter"] = "Apps & Shortcuts (*.lnk;*.exe;*.url)|*.lnk;*.exe;*.url|All Files (*.*)|*.*";
            cn["box_tile_tip_dir"] = "{0}\n文件夹 · 修改于 {1}\n双击打开 · 按住可拖出";
            tw["box_tile_tip_dir"] = "{0}\n資料夾 · 修改於 {1}\n雙擊開啟 · 按住可拖出";
            en["box_tile_tip_dir"] = "{0}\nFolder · Modified {1}\nDouble-click to open · Drag out";
            cn["box_tile_tip_file"] = "{0}\n{1} · 修改于 {2}\n双击打开 · 按住可拖出";
            tw["box_tile_tip_file"] = "{0}\n{1} · 修改於 {2}\n雙擊開啟 · 按住可拖出";
            en["box_tile_tip_file"] = "{0}\n{1} · Modified {2}\nDouble-click to open · Drag out";
            cn["box_drop_copy"] = "松开复制到收纳箱";
            tw["box_drop_copy"] = "放開複製到收納箱";
            en["box_drop_copy"] = "Release to copy into File Box";
            cn["box_drop_move"] = "松开移入收纳箱";
            tw["box_drop_move"] = "放開移入收納箱";
            en["box_drop_move"] = "Release to move into File Box";
            cn["box_import_partial_title"] = "收纳提示";
            tw["box_import_partial_title"] = "收納提示";
            en["box_import_partial_title"] = "Import Notice";
            cn["box_import_partial_msg"] = "部分项目未能完成收纳：\n{0}";
            tw["box_import_partial_msg"] = "部分項目未能完成收納：\n{0}";
            en["box_import_partial_msg"] = "Some items could not be moved:\n{0}";
            cn["box_new_folder_title"] = "新建文件夹";
            tw["box_new_folder_title"] = "新增資料夾";
            en["box_new_folder_title"] = "New Folder";
            cn["box_new_folder_prompt"] = "请输入新文件夹名称：";
            tw["box_new_folder_prompt"] = "請輸入新資料夾名稱：";
            en["box_new_folder_prompt"] = "Enter new folder name:";
            cn["box_new_folder_err"] = "创建文件夹失败：\n{0}";
            tw["box_new_folder_err"] = "建立資料夾失敗：\n{0}";
            en["box_new_folder_err"] = "Failed to create folder:\n{0}";
            cn["box_rename_title"] = "重命名";
            tw["box_rename_title"] = "重新命名";
            en["box_rename_title"] = "Rename";
            cn["box_rename_prompt"] = "请输入新名称：";
            tw["box_rename_prompt"] = "請輸入新名稱：";
            en["box_rename_prompt"] = "Enter new name:";
            cn["box_rename_err"] = "重命名失败：\n{0}";
            tw["box_rename_err"] = "重新命名失敗：\n{0}";
            en["box_rename_err"] = "Rename failed:\n{0}";
            cn["box_move_back_err"] = "移回桌面失败：\n{0}";
            tw["box_move_back_err"] = "移回桌面失敗：\n{0}";
            en["box_move_back_err"] = "Failed to move back to Desktop:\n{0}";
            cn["box_recycle_title"] = "确认移至回收站";
            tw["box_recycle_title"] = "確認移至資源回收筒";
            en["box_recycle_title"] = "Move to Recycle Bin";
            cn["box_recycle_msg"] = "确定将“{0}”移至回收站吗？";
            tw["box_recycle_msg"] = "確定將「{0}」移至資源回收筒嗎？";
            en["box_recycle_msg"] = "Move \"{0}\" to the Recycle Bin?";
            cn["box_recycle_err"] = "移至回收站失败：\n{0}";
            tw["box_recycle_err"] = "移至資源回收筒失敗：\n{0}";
            en["box_recycle_err"] = "Failed to move to Recycle Bin:\n{0}";
            cn["box_sweep_title"] = "一键收纳桌面文件";
            tw["box_sweep_title"] = "一鍵收納桌面檔案";
            en["box_sweep_title"] = "Sweep Desktop Files";
            cn["box_sweep_none"] = "当前桌面上没有需要收纳的普通文件或文件夹了（已自动跳过快捷方式）。";
            tw["box_sweep_none"] = "目前桌面上沒有需要收納的一般檔案或資料夾了（已自動略過捷徑）。";
            en["box_sweep_none"] = "No regular files or folders on the Desktop to sweep (shortcuts are skipped automatically).";
            cn["box_sweep_found"] = "发现桌面上有 {0} 个普通文件/文件夹（已跳过快捷方式）：";
            tw["box_sweep_found"] = "發現桌面上有 {0} 個一般檔案/資料夾（已略過捷徑）：";
            en["box_sweep_found"] = "Found {0} regular file(s)/folder(s) on the Desktop (shortcuts skipped):";
            cn["box_sweep_more"] = "... 等共 {0} 项";
            tw["box_sweep_more"] = "... 等共 {0} 項";
            en["box_sweep_more"] = "... {0} items total";
            cn["box_sweep_confirm"] = "\n确定将它们全部移入文件收纳箱吗？";
            tw["box_sweep_confirm"] = "\n確定將它們全部移入檔案收納箱嗎？";
            en["box_sweep_confirm"] = "\nMove all of them into the File Box?";
            cn["picker_confirm_launch"] = "确认并启动";
            tw["picker_confirm_launch"] = "確認並啟動";
            en["picker_confirm_launch"] = "Confirm & Launch";
            cn["picker_public_desktop"] = "公共桌面";
            tw["picker_public_desktop"] = "公用桌面";
            en["picker_public_desktop"] = "Public Desktop";
            cn["color_picker_live_suffix"] = "（移动鼠标实时预览）";
            tw["color_picker_live_suffix"] = "（移動滑鼠即時預覽）";
            en["color_picker_live_suffix"] = " (Hover for live preview)";
            cn["color_picker_swatch_tip"] = "#{0:X2}{1:X2}{2:X2}（悬停预览，点击锁定）";
            tw["color_picker_swatch_tip"] = "#{0:X2}{1:X2}{2:X2}（懸停預覽，點擊鎖定）";
            en["color_picker_swatch_tip"] = "#{0:X2}{1:X2}{2:X2} (Hover to preview, click to lock)";

            // v1.7.0 Starry Day/Night theme (Obsidian Gold Armillary / Amethyst Crystal Crescent)
            cn["fest_name_starry"] = "星空昼夜";
            tw["fest_name_starry"] = "星空晝夜";
            en["fest_name_starry"] = "Starry Cosmos";
            cn["fest_mode_starry"] = "星空 · 昼夜流转（白昼黑金浑天仪 / 黑夜紫晶新月）";
            tw["fest_mode_starry"] = "星空 · 晝夜流轉（白晝黑金渾天儀 / 黑夜紫晶新月）";
            en["fest_mode_starry"] = "Starry Cosmos · Day Gold Armillary / Night Crystal Moon";
            cn["set_fest_tile_starry"] = "星空 · 昼夜流转";
            tw["set_fest_tile_starry"] = "星空 · 晝夜流轉";
            en["set_fest_tile_starry"] = "Starry Cosmos";
            cn["set_starry_card"] = "星空主题 · 昼夜视觉切换";
            tw["set_starry_card"] = "星空主題 · 晝夜視覺切換";
            en["set_starry_card"] = "Starry Cosmos · Day / Night Phase";
            cn["set_starry_phase_label"] = "昼夜形态";
            tw["set_starry_phase_label"] = "晝夜形態";
            en["set_starry_phase_label"] = "Phase Mode";
            cn["starry_mode_auto"] = "自动 (06:00–18:00)";
            tw["starry_mode_auto"] = "自動 (06:00–18:00)";
            en["starry_mode_auto"] = "Auto (06–18)";
            cn["starry_mode_day"] = "预览白昼 · 黑金";
            tw["starry_mode_day"] = "預覽白晝 · 黑金";
            en["starry_mode_day"] = "Day · Gold";
            cn["starry_mode_night"] = "预览黑夜 · 紫晶";
            tw["starry_mode_night"] = "預覽黑夜 · 紫晶";
            en["starry_mode_night"] = "Night · Crystal";
            cn["starry_phase_day_short"] = "白昼黑金";
            tw["starry_phase_day_short"] = "白晝黑金";
            en["starry_phase_day_short"] = "Day Gold";
            cn["starry_phase_night_short"] = "黑夜紫晶";
            tw["starry_phase_night_short"] = "黑夜紫晶";
            en["starry_phase_night_short"] = "Night Moon";
            cn["starry_phase_day_full"] = "白昼 · 黑金浑天仪（3D 旋转刻度环 + 鎏金四芒星悬停 + 星轨玻璃文件夹）";
            tw["starry_phase_day_full"] = "白晝 · 黑金渾天儀（3D 旋轉刻度環 + 鎏金四芒星懸停 + 星軌玻璃資料夾）";
            en["starry_phase_day_full"] = "Day · Obsidian Gold Armillary (3D rings, golden starburst hover & orbital glass folders)";
            cn["starry_phase_night_full"] = "黑夜 · 紫晶新月（多面水晶折射 + 飘逸星云丝带 + 紫晶菱星悬停 + 银河文件夹）";
            tw["starry_phase_night_full"] = "黑夜 · 紫晶新月（多面水晶折射 + 飄逸星雲絲帶 + 紫晶菱星懸停 + 銀河資料夾）";
            en["starry_phase_night_full"] = "Night · Amethyst Crystal Crescent (faceted moon, silk nebula ribbons & galaxy folders)";
            cn["set_starry_phase_desc"] = "当前形态：{0}。点击切换按钮会自动启用星空主题，点击浑天仪或紫晶新月可触发宇宙彩蛋爆发。";
            tw["set_starry_phase_desc"] = "目前形態：{0}。點擊切換按鈕會自動啟用星空主題，點擊渾天儀或紫晶新月可觸發宇宙彩蛋爆發。";
            en["set_starry_phase_desc"] = "Active: {0}. Switching activates Starry Cosmos immediately. Click the armillary sphere or crystal moon for an interactive burst.";
            cn["set_fest_scale_label"] = "饰件大小（默认 60% 最小精致档）";
            tw["set_fest_scale_label"] = "飾件大小（預設 60% 最小精緻檔）";
            en["set_fest_scale_label"] = "Ornament Size (Default 60% Minimal)";
            cn["set_fest_scale_desc"] = "实时缩放外框饰件（60%–150%），每套主题仅最具代表性的主饰件微放大约 1.4×。若传送带紧贴屏幕顶部，顶部饰件会自动防裁切缩放。";
            tw["set_fest_scale_desc"] = "即時縮放外框飾件（60%–150%），每套主題僅最具代表性的主飾件微放大約 1.4×。若傳送帶緊貼螢幕頂部，頂部飾件會自動防裁切縮放。";
            en["set_fest_scale_desc"] = "Scale outer ornaments in real time (60%–150%). Only each theme's signature hero piece is slightly enlarged (~1.4x). Top pieces shrink gently near the top screen edge to avoid clipping.";
            cn["fest_hero_hold_tip"] = "短按：星光特效 · 长按 0.55 秒：开启全屏 3D 粒子彩蛋秀";
            tw["fest_hero_hold_tip"] = "短按：星光特效 · 長按 0.55 秒：開啟全螢幕 3D 粒子彩蛋秀";
            en["fest_hero_hold_tip"] = "Click: sparkle burst · Hold 0.55s: full-screen 3D particle show";
            cn["fest_creeper_tip"] = "点击引爆苦力怕！把图标炸飞到桌面弹跳（左键或 Esc 立即恢复）";
            tw["fest_creeper_tip"] = "點擊引爆苦力怕！把圖示炸飛到桌面彈跳（左鍵或 Esc 立即恢復）";
            en["fest_creeper_tip"] = "Click to trigger Creeper blast! Bounces icons across desktop (click or Esc to restore)";
            cn["easter_exit_hint"] = "鼠标左键点击任意处或按 Esc 立即退出恢复";
            tw["easter_exit_hint"] = "滑鼠左鍵點擊任意處或按 Esc 立即退出恢復";
            en["easter_exit_hint"] = "Left-click anywhere or press Esc to exit and restore";

            // Phase 1 Data Safety, Cross-Mode Lock, FileBox 3-Way Drop, Recovery Manager & Safe Uninstaller
            cn["btn_cancel"] = "取消";
            tw["btn_cancel"] = "取消";
            en["btn_cancel"] = "Cancel";
            cn["btn_close"] = "关闭";
            tw["btn_close"] = "關閉";
            en["btn_close"] = "Close";
            cn["inst_conflict_title"] = "琉璃桌面已在运行";
            tw["inst_conflict_title"] = "琉璃桌面已在執行";
            en["inst_conflict_title"] = "GlassDesk Is Already Running";
            cn["inst_conflict_msg"] = "检测到另一个琉璃桌面实例（{0}）正在管理当前桌面：\n{1}\n\n便携版与安装版不能同时管理同一桌面。请先右键系统托盘图标退出已有实例后再启动。";
            tw["inst_conflict_msg"] = "偵測到另一個琉璃桌面執行個體（{0}）正在管理目前桌面：\n{1}\n\n可攜版與安裝版不能同時管理同一桌面。請先右鍵系統匣圖示退出已有執行個體後再啟動。";
            en["inst_conflict_msg"] = "Another GlassDesk instance ({0}) is already managing this desktop:\n{1}\n\nPortable and installed editions cannot manage the same desktop at the same time. Please exit the existing instance from the system tray first.";
            cn["inst_mode_installed"] = "安装版";
            tw["inst_mode_installed"] = "安裝版";
            en["inst_mode_installed"] = "Installed";
            cn["inst_mode_portable"] = "便携版";
            tw["inst_mode_portable"] = "可攜版";
            en["inst_mode_portable"] = "Portable";

            cn["wizard_mode_keep"] = "保留桌面并导入（推荐默认）";
            tw["wizard_mode_keep"] = "保留桌面並匯入（推薦預設）";
            en["wizard_mode_keep"] = "Keep on desktop & import (Recommended default)";
            cn["wizard_mode_move"] = "仅在传送带显示（核对副本后从桌面移出，可随时还原）";
            tw["wizard_mode_move"] = "僅在傳送帶顯示（核對副本後從桌面移出，可隨時還原）";
            en["wizard_mode_move"] = "Show in conveyor only (moves off desktop after copy verification; always restorable)";
            cn["wizard_auto_new_cb"] = "以后自动收纳桌面新增快捷方式（默认关闭；公共桌面项不自动移出）";
            tw["wizard_auto_new_cb"] = "以後自動收納桌面新增捷徑（預設關閉；公用桌面項不自動移出）";
            en["wizard_auto_new_cb"] = "Auto-collect new desktop shortcuts later (off by default; Public Desktop skipped)";

            cn["box_drop_link"] = "仅创建入口 (.lnk)";
            tw["box_drop_link"] = "僅建立入口 (.lnk)";
            en["box_drop_link"] = "Create shortcut only (.lnk)";
            cn["box_drop_ask_hint"] = "松手后选择：移动 / 复制 / 仅创建入口";
            tw["box_drop_ask_hint"] = "放開後選擇：移動 / 複製 / 僅建立入口";
            en["box_drop_ask_hint"] = "Release to choose: Move / Copy / Shortcut";
            cn["box_drop_mod_hint"] = "Shift 移动 · Ctrl 复制 · Alt 仅创建入口";
            tw["box_drop_mod_hint"] = "Shift 移動 · Ctrl 複製 · Alt 僅建立入口";
            en["box_drop_mod_hint"] = "Shift: Move · Ctrl: Copy · Alt: Shortcut only";
            cn["box_drop_target_fmt"] = "目标目录：{0}";
            tw["box_drop_target_fmt"] = "目標目錄：{0}";
            en["box_drop_target_fmt"] = "Target folder: {0}";
            cn["box_drop_dlg_title"] = "选择放入收纳箱的方式";
            tw["box_drop_dlg_title"] = "選擇放入收納箱的方式";
            en["box_drop_dlg_title"] = "Choose How to Add to FileBox";
            cn["box_drop_dlg_h1"] = "即将添加 {0} 个项目到文件收纳箱";
            tw["box_drop_dlg_h1"] = "即將新增 {0} 個項目到檔案收納箱";
            en["box_drop_dlg_h1"] = "Adding {0} item(s) to FileBox";
            cn["box_drop_dlg_note"] = "提示：传送带管理快捷方式，文件收纳箱存放真实文件。请选择本次操作方式：";
            tw["box_drop_dlg_note"] = "提示：傳送帶管理捷徑，檔案收納箱存放真實檔案。請選擇本次操作方式：";
            en["box_drop_dlg_note"] = "Note: Conveyors manage shortcuts, while FileBox holds real files. Choose how to handle these items:";
            cn["box_drop_btn_copy"] = "复制到收纳箱";
            tw["box_drop_btn_copy"] = "複製到收納箱";
            en["box_drop_btn_copy"] = "Copy to FileBox";
            cn["box_drop_btn_move"] = "移动到收纳箱";
            tw["box_drop_btn_move"] = "移動到收納箱";
            en["box_drop_btn_move"] = "Move to FileBox";
            cn["box_drop_btn_link"] = "仅创建入口";
            tw["box_drop_btn_link"] = "僅建立入口";
            en["box_drop_btn_link"] = "Shortcut Only";
            cn["box_drop_remember_cb"] = "记住此选择（按住 Ctrl/Alt/Shift 仍可临时切换）";
            tw["box_drop_remember_cb"] = "記住此選擇（按住 Ctrl/Alt/Shift 仍可臨時切換）";
            en["box_drop_remember_cb"] = "Remember choice (Ctrl/Alt/Shift still override)";

            cn["tray_recovery_mgr"] = "快捷方式恢复记录与导出…";
            tw["tray_recovery_mgr"] = "捷徑恢復記錄與匯出…";
            en["tray_recovery_mgr"] = "Shortcut Recovery Manager...";
            cn["tray_uninstall"] = "恢复桌面 / 卸载琉璃桌面…";
            tw["tray_uninstall"] = "恢復桌面 / 解除安裝琉璃桌面…";
            en["tray_uninstall"] = "Restore Desktop / Uninstall...";

            cn["rec_title"] = "快捷方式恢复管理器";
            tw["rec_title"] = "捷徑恢復管理員";
            en["rec_title"] = "Shortcut Recovery Manager";
            cn["rec_h1"] = "托管快捷方式溯源与安全恢复";
            tw["rec_h1"] = "託管捷徑溯源與安全恢復";
            en["rec_h1"] = "Managed Shortcut Provenance & Recovery";
            cn["rec_summary_fmt"] = "共记录 {0} 项 · 当前待还原 {1} 项 · 失败 {2} 项（关闭「自动收纳」不影响随时恢复已收纳项目）";
            tw["rec_summary_fmt"] = "共記錄 {0} 項 · 目前待還原 {1} 項 · 失敗 {2} 項（關閉「自動收納」不影響隨時恢復已收納項目）";
            en["rec_summary_fmt"] = "{0} tracked · {1} awaiting restore · {2} failed (turning off auto-collect never blocks restoring collected items)";
            cn["rec_empty"] = "当前暂无已托管的快捷方式记录。";
            tw["rec_empty"] = "目前暫無已託管的捷徑記錄。";
            en["rec_empty"] = "No managed shortcut records yet.";
            cn["rec_st_managed"] = "待还原";
            tw["rec_st_managed"] = "待還原";
            en["rec_st_managed"] = "Collected";
            cn["rec_st_failed"] = "还原失败";
            tw["rec_st_failed"] = "還原失敗";
            en["rec_st_failed"] = "Failed";
            cn["rec_st_restored"] = "已还原";
            tw["rec_st_restored"] = "已還原";
            en["rec_st_restored"] = "Restored";
            cn["rec_st_kept"] = "保留在桌面";
            tw["rec_st_kept"] = "保留在桌面";
            en["rec_st_kept"] = "Kept";
            cn["rec_origin_public"] = "公共桌面";
            tw["rec_origin_public"] = "公用桌面";
            en["rec_origin_public"] = "Public Desktop";
            cn["rec_meta_fmt"] = "来源：{0}  |  副本ID：{1}  |  原坐标：{2}";
            tw["rec_meta_fmt"] = "來源：{0}  |  副本ID：{1}  |  原座標：{2}";
            en["rec_meta_fmt"] = "Source: {0}  |  Copy ID: {1}  |  Pos: {2}";
            cn["rec_err_fmt"] = "失败原因：{0}";
            tw["rec_err_fmt"] = "失敗原因：{0}";
            en["rec_err_fmt"] = "Error: {0}";
            cn["rec_btn_retry"] = "重试还原";
            tw["rec_btn_retry"] = "重試還原";
            en["rec_btn_retry"] = "Retry";
            cn["rec_btn_export"] = "导出…";
            tw["rec_btn_export"] = "匯出…";
            en["rec_btn_export"] = "Export...";
            cn["rec_btn_locate"] = "定位副本";
            tw["rec_btn_locate"] = "定位副本";
            en["rec_btn_locate"] = "Locate";
            cn["rec_open_box"] = "打开收纳箱文件夹";
            tw["rec_open_box"] = "開啟收納箱資料夾";
            en["rec_open_box"] = "Open FileBox Folder";
            cn["rec_open_idx"] = "定位恢复索引";
            tw["rec_open_idx"] = "定位恢復索引";
            en["rec_open_idx"] = "Locate Recovery Index";
            cn["rec_restore_all"] = "一键还原全部已收纳";
            tw["rec_restore_all"] = "一鍵還原全部已收納";
            en["rec_restore_all"] = "Restore All Collected";
            cn["rec_batch_partial"] = "已还原 {0} 项，另有 {1} 项还原失败（副本与索引已保留，请查看列表中的失败原因并重试或导出）。";
            tw["rec_batch_partial"] = "已還原 {0} 項，另有 {1} 項還原失敗（副本與索引已保留，請檢視清單中的失敗原因並重試或匯出）。";
            en["rec_batch_partial"] = "Restored {0} item(s), {1} failed (backups and index preserved; review errors to retry or export).";
            cn["rec_export_ok"] = "已安全导出副本到：\n{0}";
            tw["rec_export_ok"] = "已安全匯出副本到：\n{0}";
            en["rec_export_ok"] = "Exported shortcut copy safely to:\n{0}";

            cn["uninst_win_title"] = "卸载琉璃桌面 · GlassDesk";
            tw["uninst_win_title"] = "解除安裝琉璃桌面 · GlassDesk";
            en["uninst_win_title"] = "Uninstall GlassDesk";
            cn["uninst_h1"] = "要卸载琉璃桌面吗？";
            tw["uninst_h1"] = "要解除安裝琉璃桌面嗎？";
            en["uninst_h1"] = "Uninstall GlassDesk?";
            cn["uninst_body"] = "我们会把收纳的快捷方式放回桌面，保留收纳箱里的文件。你也可以先恢复桌面，稍后再决定。";
            tw["uninst_body"] = "我們會把收納的捷徑放回桌面，保留收納箱裡的檔案。你也可以先恢復桌面，稍後再決定。";
            en["uninst_body"] = "We will restore your collected shortcuts back to the desktop and keep all files inside FileBox. You can also restore your desktop first and decide later.";
            cn["uninst_stat_shortcuts"] = "• 待还原到桌面的托管快捷方式：{0} 项（同名冲突自动保留新旧文件，绝不覆盖）";
            tw["uninst_stat_shortcuts"] = "• 待還原到桌面的託管捷徑：{0} 項（同名衝突自動保留新舊檔案，絕不覆蓋）";
            en["uninst_stat_shortcuts"] = "• Collected shortcuts to restore: {0} (conflicts keep both files, never overwriting)";
            cn["uninst_box_keep_title"] = "• 文件收纳箱真实内容将完整保留：";
            tw["uninst_box_keep_title"] = "• 檔案收納箱真實內容將完整保留：";
            en["uninst_box_keep_title"] = "• FileBox real files will be fully preserved:";
            cn["uninst_open_folder"] = "打开文件夹";
            tw["uninst_open_folder"] = "開啟資料夾";
            en["uninst_open_folder"] = "Open Folder";
            cn["uninst_box_inside_warn"] = "已检测到收纳箱目录位于程序目录内：卸载时只会删除琉璃桌面自身文件，绝不会删除你的收纳箱内容。";
            tw["uninst_box_inside_warn"] = "已偵測到收納箱目錄位於程式目錄內：解除安裝時只會刪除琉璃桌面自身檔案，絕不會刪除你的收納箱內容。";
            en["uninst_box_inside_warn"] = "FileBox is located inside the app folder: only GlassDesk's own files will be removed; your FileBox contents are protected.";
            cn["uninst_stat_startup"] = "• 开机自启项（仅清理本程序创建的条目）：{0}";
            tw["uninst_stat_startup"] = "• 開機自啟項（僅清理本程式建立的項目）：{0}";
            en["uninst_stat_startup"] = "• Startup entry (only entries owned by GlassDesk): {0}";
            cn["uninst_yes_remove"] = "已启用（卸载时清理）";
            tw["uninst_yes_remove"] = "已啟用（解除安裝時清理）";
            en["uninst_yes_remove"] = "Enabled (will remove)";
            cn["uninst_none"] = "未创建";
            tw["uninst_none"] = "未建立";
            en["uninst_none"] = "None";
            cn["uninst_tb_conflict_h"] = "检测到你曾手动修改过 {0} 外观，卸载时如何处理？";
            tw["uninst_tb_conflict_h"] = "偵測到你曾手動修改過 {0} 外觀，解除安裝時如何處理？";
            en["uninst_tb_conflict_h"] = "Detected manual changes to {0} after GlassDesk ran. How should we proceed?";
            cn["uninst_tb_keep_manual"] = "保留我当前的手动任务栏设置（推荐）";
            tw["uninst_tb_keep_manual"] = "保留我目前的手動工作列設定（推薦）";
            en["uninst_tb_keep_manual"] = "Keep my current manual taskbar settings (Recommended)";
            cn["uninst_tb_restore_orig"] = "还原为使用琉璃桌面之前的备份外观";
            tw["uninst_tb_restore_orig"] = "還原為使用琉璃桌面之前的備份外觀";
            en["uninst_tb_restore_orig"] = "Restore backup appearance from before GlassDesk";
            cn["uninst_feedback_lbl"] = "愿意告诉我们哪里不合适吗？（选填，可跳过；仅保存在本机）";
            tw["uninst_feedback_lbl"] = "願意告訴我們哪裡不合適嗎？（選填，可略過；僅儲存在本機）";
            en["uninst_feedback_lbl"] = "Want to tell us what didn't work for you? (Optional, saved locally only)";
            cn["uninst_btn_restore"] = "先恢复桌面";
            tw["uninst_btn_restore"] = "先恢復桌面";
            en["uninst_btn_restore"] = "Restore Desktop First";
            cn["uninst_btn_continue"] = "继续卸载";
            tw["uninst_btn_continue"] = "繼續解除安裝";
            en["uninst_btn_continue"] = "Continue Uninstall";
            cn["uninst_restored_keep_app"] = "已恢复 {0} 个快捷方式到桌面并停止自动收纳，琉璃桌面尚未卸载。";
            tw["uninst_restored_keep_app"] = "已恢復 {0} 個捷徑到桌面並停止自動收納，琉璃桌面尚未解除安裝。";
            en["uninst_restored_keep_app"] = "Restored {0} shortcut(s) to the desktop and paused auto-collection. GlassDesk remains installed.";
            cn["uninst_restore_failed_halt"] = "有 {0} 个快捷方式还原失败！为防止资料丢失，已暂停删除程序文件，并保留所有副本与 recovery_index.json。\n\n请在接下来的窗口中重试或手动导出。";
            tw["uninst_restore_failed_halt"] = "有 {0} 個捷徑還原失敗！為防止資料遺失，已暫停刪除程式檔案，並保留所有副本與 recovery_index.json。\n\n請在接下來的視窗中重試或手動匯出。";
            en["uninst_restore_failed_halt"] = "{0} shortcut(s) failed to restore! To prevent data loss, file removal is paused and all backups + recovery_index.json remain intact.\n\nPlease retry or export them in the Recovery Manager.";
            cn["uninst_done_installed"] = "卸载完成！已还原 {0} 个快捷方式，清理了本程序创建的启动项与程序文件。\n\n文件收纳箱内容已完整保留在：\n{1}";
            tw["uninst_done_installed"] = "解除安裝完成！已還原 {0} 個捷徑，清理了本程式建立的啟動項與程式檔案。\n\n檔案收納箱內容已完整保留在：\n{1}";
            en["uninst_done_installed"] = "Uninstall complete! Restored {0} shortcut(s) and cleaned up GlassDesk-owned entries.\n\nYour FileBox files remain safely preserved at:\n{1}";
            cn["uninst_done_portable"] = "清理完成！已还原 {0} 个快捷方式、恢复任务栏并移除自启项。当前为便携版，你可以随时手动删除 GlassDesk.exe。\n\n文件收纳箱内容已完整保留在：\n{1}";
            tw["uninst_done_portable"] = "清理完成！已還原 {0} 個捷徑、恢復工作列並移除自啟項。目前為可攜版，你可以隨時手動刪除 GlassDesk.exe。\n\n檔案收納箱內容已完整保留在：\n{1}";
            en["uninst_done_portable"] = "Cleanup complete! Restored {0} shortcut(s), reverted taskbar, and removed startup entry. In portable mode you may delete GlassDesk.exe anytime.\n\nYour FileBox files remain safely preserved at:\n{1}";

            // Phase 2: 3-tab unified Settings Center, strict preview-before-apply draft basket, 4-tier performance presets, monitor recovery, pinned apps & reorder undo
            cn["set_nav3_system"] = "系统与设置";
            tw["set_nav3_system"] = "系統與設定";
            en["set_nav3_system"] = "System & Settings";
            cn["set_nav3_system_sub"] = "传送带、文件收纳箱、性能四档、显示器找回、语言音效与恢复（实时预览，点应用保存）";
            tw["set_nav3_system_sub"] = "傳送帶、檔案收納箱、效能四檔、顯示器找回、語言音效與恢復（即時預覽，點套用儲存）";
            en["set_nav3_system_sub"] = "Conveyors, FileBox, 4-tier performance, displays, audio & recovery (live preview)";
            cn["set_nav3_appearance"] = "外观与样式";
            tw["set_nav3_appearance"] = "外觀與樣式";
            en["set_nav3_appearance"] = "Appearance & Style";
            cn["set_nav3_appearance_sub"] = "实时显示在桌面：点击「应用」后写入配置并同步任务栏，直接退出将自动还原";
            tw["set_nav3_appearance_sub"] = "即時顯示在桌面：點擊「套用」後寫入設定並同步工作列，直接退出將自動還原";
            en["set_nav3_appearance_sub"] = "Live desktop preview: saved & synced to taskbar on Apply, reverted if discarded";
            cn["set_nav3_themes"] = "主题和商店";
            tw["set_nav3_themes"] = "主題與商店";
            en["set_nav3_themes"] = "Themes & Store";
            cn["set_nav3_themes_sub"] = "基本主题设置、已下载离线主题与官方主题商店（桌面实时预览，点应用保存）";
            tw["set_nav3_themes_sub"] = "基本主題設定、已下載離線主題與官方主題商店（桌面即時預覽，點套用儲存）";
            en["set_nav3_themes_sub"] = "Theme basics, downloaded offline themes & official store (live desktop preview)";
            cn["set_side_rule_hint"] = "全局设置全部实时显示在桌面，点击「应用」才保存，不点应用退出自动还原；右键菜单可直接即时切换。";
            tw["set_side_rule_hint"] = "全域設定全部即時顯示在桌面，點擊「套用」才儲存，不點套用退出自動還原；右鍵選單可直接即時切換。";
            en["set_side_rule_hint"] = "All settings preview live on desktop; click Apply to save or exit/discard to revert. Context menus switch immediately.";
            cn["set_pinned_target_lbl"] = "编辑对象";
            tw["set_pinned_target_lbl"] = "編輯對象";
            en["set_pinned_target_lbl"] = "Target";
            cn["set_tag_custom"] = "独立";
            tw["set_tag_custom"] = "獨立";
            en["set_tag_custom"] = "Custom";
            cn["set_tag_follow_sys"] = "跟随系统";
            tw["set_tag_follow_sys"] = "跟隨系統";
            en["set_tag_follow_sys"] = "System";
            cn["set_wall_twilight"] = "暮紫";
            tw["set_wall_twilight"] = "暮紫";
            en["set_wall_twilight"] = "Twilight";
            cn["set_wall_light"] = "浅色";
            tw["set_wall_light"] = "淺色";
            en["set_wall_light"] = "Light";
            cn["set_wall_dark"] = "深色";
            tw["set_wall_dark"] = "深色";
            en["set_wall_dark"] = "Dark";
            cn["set_preview_draft_tag"] = "草稿预览";
            tw["set_preview_draft_tag"] = "草稿預覽";
            en["set_preview_draft_tag"] = "Draft";
            cn["set_btn_revert"] = "撤销修改";
            tw["set_btn_revert"] = "復原修改";
            en["set_btn_revert"] = "Revert";
            cn["set_btn_apply"] = "应用";
            tw["set_btn_apply"] = "套用";
            en["set_btn_apply"] = "Apply";
            cn["set_footer_clean"] = "已应用 · 桌面、任务栏与预览已同步";
            tw["set_footer_clean"] = "已套用 · 桌面、工作列與預覽已同步";
            en["set_footer_clean"] = "Applied - desktop, taskbar & preview are in sync";
            cn["set_footer_sys_instant"] = "当前页即时生效 · 外观与主题暂无未应用草稿";
            tw["set_footer_sys_instant"] = "目前頁面即時生效 · 外觀與主題暫無未套用草稿";
            en["set_footer_sys_instant"] = "Instant apply on this page - no pending appearance drafts";
            cn["set_footer_dirty"] = "实时预览中 · {0} 项未保存（点「应用」保存并同步任务栏，退出不保存将还原）";
            tw["set_footer_dirty"] = "即時預覽中 · {0} 項未儲存（點「套用」儲存並同步工作列，退出不儲存將還原）";
            en["set_footer_dirty"] = "Live preview - {0} unsaved change(s) (click Apply to save, or discard to revert)";
            cn["set_close_draft_title"] = "有未保存的设置修改";
            tw["set_close_draft_title"] = "有未儲存的設定修改";
            en["set_close_draft_title"] = "Unsaved Settings Changes";
            cn["set_close_draft_msg"] = "当前有 {0} 项修改正在桌面实时预览，尚未写入配置。选择「放弃」将把桌面全部还原为修改前状态：";
            tw["set_close_draft_msg"] = "目前有 {0} 項修改正在桌面即時預覽，尚未寫入設定。選擇「放棄」將把桌面全部還原為修改前狀態：";
            en["set_close_draft_msg"] = "You have {0} unsaved change(s) currently previewing live on desktop. Choosing Discard restores everything to its prior state:";
            cn["set_close_draft_discard"] = "放弃";
            tw["set_close_draft_discard"] = "放棄";
            en["set_close_draft_discard"] = "Discard";
            cn["set_close_draft_continue"] = "继续编辑";
            tw["set_close_draft_continue"] = "繼續編輯";
            en["set_close_draft_continue"] = "Keep Editing";

            cn["set_grp_dock_title"] = "传送带管理（共 {0} 条）";
            tw["set_grp_dock_title"] = "傳送帶管理（共 {0} 條）";
            en["set_grp_dock_title"] = "Conveyor Management ({0})";
            cn["set_hide_names_focus_desc"] = "隐藏静态应用文字；鼠标悬停或键盘 Tab / 方向键聚焦时自动浮现名称";
            tw["set_hide_names_focus_desc"] = "隱藏靜態應用文字；滑鼠懸停或鍵盤 Tab / 方向鍵聚焦時自動浮現名稱";
            en["set_hide_names_focus_desc"] = "Hide static labels; automatically show name on hover or keyboard focus (Tab / Arrow keys)";
            cn["set_dock_pin_tip"] = "提示：右键传送带图标可「固定到左侧」（滚轮翻页或循环滚动时保持静止）；拖拽排序后可按 Ctrl+Z 或点击底部提示撤销。";
            tw["set_dock_pin_tip"] = "提示：右鍵傳送帶圖示可「固定到左側」（滾輪翻頁或循環捲動時保持靜止）；拖曳排序後可按 Ctrl+Z 或點擊底部提示復原。";
            en["set_dock_pin_tip"] = "Tip: Right-click any icon to pin it to the left (stays fixed while scrolling/paging). Press Ctrl+Z after drag-reordering to undo.";
            cn["set_grp_box_title"] = "文件收纳箱";
            tw["set_grp_box_title"] = "檔案收納箱";
            en["set_grp_box_title"] = "File Box";
            cn["set_box_drop_default_label"] = "拖入文件时的默认操作";
            tw["set_box_drop_default_label"] = "拖入檔案時的預設操作";
            en["set_box_drop_default_label"] = "Default action when dropping files";
            cn["set_box_drop_ask"] = "每次询问（推荐）";
            tw["set_box_drop_ask"] = "每次詢問（推薦）";
            en["set_box_drop_ask"] = "Ask every time (Recommended)";
            cn["drop_mode_copy"] = "复制到收纳箱";
            tw["drop_mode_copy"] = "複製到收納箱";
            en["drop_mode_copy"] = "Copy to FileBox";
            cn["drop_mode_move"] = "移动到收纳箱";
            tw["drop_mode_move"] = "移動到收納箱";
            en["drop_mode_move"] = "Move to FileBox";
            cn["drop_mode_shortcut"] = "仅创建入口";
            tw["drop_mode_shortcut"] = "僅建立入口";
            en["drop_mode_shortcut"] = "Create shortcut only";

            cn["set_grp_perf_title"] = "性能预设与功耗保护";
            tw["set_grp_perf_title"] = "效能預設與功耗保護";
            en["set_grp_perf_title"] = "Performance Presets & Power";
            cn["perf_rec_badge"] = "推荐";
            tw["perf_rec_badge"] = "推薦";
            en["perf_rec_badge"] = "Rec";
            cn["perf_tier_low"] = "低功耗";
            tw["perf_tier_low"] = "低功耗";
            en["perf_tier_low"] = "Low Power";
            cn["perf_tier_low_short"] = "静态玻璃 · 停常驻粒子";
            tw["perf_tier_low_short"] = "靜態玻璃 · 停常駐粒子";
            en["perf_tier_low_short"] = "Static glass, no ambient particles";
            cn["perf_tier_balanced"] = "中性能";
            tw["perf_tier_balanced"] = "中效能";
            en["perf_tier_balanced"] = "Balanced";
            cn["perf_tier_balanced_short"] = "缓存玻璃 · 空闲停播";
            tw["perf_tier_balanced_short"] = "快取玻璃 · 閒置停播";
            en["perf_tier_balanced_short"] = "Cached glass, pause when idle";
            cn["perf_tier_high"] = "高性能";
            tw["perf_tier_high"] = "高效能";
            en["perf_tier_high"] = "High";
            cn["perf_tier_high_short"] = "动态倒影 · 适量粒子";
            tw["perf_tier_high_short"] = "動態倒影 · 適量粒子";
            en["perf_tier_high_short"] = "Dynamic reflection & particles";
            cn["perf_tier_ultra"] = "极致体验";
            tw["perf_tier_ultra"] = "極致體驗";
            en["perf_tier_ultra"] = "Ultra";
            cn["perf_tier_ultra_fps"] = "屏幕刷新率";
            tw["perf_tier_ultra_fps"] = "螢幕更新率";
            en["perf_tier_ultra_fps"] = "Native Hz";
            cn["perf_tier_ultra_short"] = "高质量折射 · 完整特效";
            tw["perf_tier_ultra_short"] = "高品質折射 · 完整特效";
            en["perf_tier_ultra_short"] = "Full refraction & effects";
            cn["perf_impact_hdr"] = "当前档位影响（{0} · 无损上限层，不改写已保存的外观偏好）：";
            tw["perf_impact_hdr"] = "目前檔位影響（{0} · 無損上限層，不改寫已儲存的外觀偏好）：";
            en["perf_impact_hdr"] = "Active preset impact ({0} - non-destructive runtime cap):";
            cn["perf_impact_custom_hdr"] = "当前为「自定义」帧率（基于「{0}」档 · 保留原始外观偏好）：";
            tw["perf_impact_custom_hdr"] = "目前為「自訂」影格率（基於「{0}」檔 · 保留原始外觀偏好）：";
            en["perf_impact_custom_hdr"] = "Custom frame rate (based on {0} - saved preferences preserved):";
            cn["perf_impact_low"] = "• 交互帧率上限：30 FPS（完全静止时零重绘）\n• 玻璃与倒影：静态玻璃，运行时临时关闭倒影与动态模糊\n• 主题动画：静态装饰，停止常驻粒子与光泽跟随";
            tw["perf_impact_low"] = "• 互動影格率上限：30 FPS（完全靜止時零重繪）\n• 玻璃與倒影：靜態玻璃，執行時暫時關閉倒影與動態模糊\n• 主題動畫：靜態裝飾，停止常駐粒子與光澤跟隨";
            en["perf_impact_low"] = "- Cap: 30 FPS (0 redraw when idle)\n- Glass & reflection: Static glass, dynamic reflection temporarily suppressed\n- Theme animation: Static decor, ambient particles stopped";
            cn["perf_impact_balanced"] = "• 交互帧率上限：60 FPS（完全静止时零重绘）\n• 玻璃与倒影：缓存玻璃背景；若开启倒影则静态缓存渲染、不逐帧波动\n• 主题动画：悬停/滚动/交互时播放，空闲自动停播";
            tw["perf_impact_balanced"] = "• 互動影格率上限：60 FPS（完全靜止時零重繪）\n• 玻璃與倒影：快取玻璃背景；若開啟倒影則靜態快取渲染、不逐格波動\n• 主題動畫：懸停/捲動/互動時播放，閒置自動停播";
            en["perf_impact_balanced"] = "- Cap: 60 FPS (0 redraw when idle)\n- Glass & reflection: Cached glass; static reflection if enabled\n- Theme animation: Plays during interaction, stops when idle";
            cn["perf_impact_high"] = "• 交互帧率上限：最高 120 FPS（完全静止时零重绘）\n• 玻璃与倒影：允许动态水波倒影与高分材质噪点，限制刷新频率\n• 主题动画：适量常驻粒子，仅渲染可见区域";
            tw["perf_impact_high"] = "• 互動影格率上限：最高 120 FPS（完全靜止時零重繪）\n• 玻璃與倒影：允許動態水波倒影與高分材質噪點，限制重新整理頻率\n• 主題動畫：適量常駐粒子，僅渲染可見區域";
            en["perf_impact_high"] = "- Cap: up to 120 FPS (0 redraw when idle)\n- Glass & reflection: Dynamic wave reflection with throttled refresh\n- Theme animation: Moderate ambient particles, visible area only";
            cn["perf_impact_ultra"] = "• 交互帧率上限：跟随屏幕刷新率（完全静止时零重绘）\n• 玻璃与倒影：高质量 5 层水波倒影与完整液态折射\n• 主题动画：完整特效，仍保留全屏避让与锁屏暂停";
            tw["perf_impact_ultra"] = "• 互動影格率上限：跟隨螢幕更新率（完全靜止時零重繪）\n• 玻璃與倒影：高品質 5 層水波倒影與完整液態折射\n• 主題動畫：完整特效，仍保留全螢幕避讓與鎖定螢幕暫停";
            en["perf_impact_ultra"] = "- Cap: native monitor refresh rate (0 redraw when idle)\n- Glass & reflection: High-quality 5-slice reflection & full refraction\n- Theme animation: Full effects with fullscreen avoidance & lock pause";
            cn["perf_manual_custom_hint"] = "手动调整帧率后会显示「自定义」状态，绝不会永久覆盖你原有的倒影与外观设置。";
            tw["perf_manual_custom_hint"] = "手動調整影格率後會顯示「自訂」狀態，絕不會永久覆寫你原有的倒影與外觀設定。";
            en["perf_manual_custom_hint"] = "Manually adjusting FPS switches the label to Custom without overwriting your saved appearance settings.";
            cn["perf_lock_pause_title"] = "锁屏时暂停动画";
            tw["perf_lock_pause_title"] = "鎖定螢幕時暫停動畫";
            en["perf_lock_pause_title"] = "Pause animations on lock screen";
            cn["perf_lock_pause_desc"] = "系统锁屏或断开会话时立即停止所有绘制循环，解锁后自动恢复";
            tw["perf_lock_pause_desc"] = "系統鎖定螢幕或中斷連線時立即停止所有繪製迴圈，解鎖後自動恢復";
            en["perf_lock_pause_desc"] = "Stop all render loops immediately when locked and resume automatically upon unlock";
            cn["perf_fs_avoid_title"] = "全屏游戏或演示时避让";
            tw["perf_fs_avoid_title"] = "全螢幕遊戲或簡報時避讓";
            en["perf_fs_avoid_title"] = "Avoid focus in fullscreen apps";
            cn["perf_fs_avoid_desc"] = "仅对运行全屏应用的显示器取消置顶抢焦点与抽屉弹出，不影响副屏组件";
            tw["perf_fs_avoid_desc"] = "僅對執行全螢幕應用的顯示器取消置頂搶焦點與抽屜彈出，不影響副螢幕元件";
            en["perf_fs_avoid_desc"] = "Per-monitor detection: suppresses topmost pop-outs & animations only on the fullscreen display";
            cn["perf_batt_low_title"] = "拔电时自动临时切换低功耗";
            tw["perf_batt_low_title"] = "拔除電源時自動暫時切換低功耗";
            en["perf_batt_low_title"] = "Auto low-power on battery";
            cn["perf_batt_low_desc"] = "笔记本使用电池时临时降至 30 FPS 静态玻璃，插电后无损恢复原档位（台式机无电池不触发）";
            tw["perf_batt_low_desc"] = "筆電使用電池時暫時降至 30 FPS 靜態玻璃，插電後無損恢復原檔位（桌機無電池不觸發）";
            en["perf_batt_low_desc"] = "Temporarily switches laptops to 30 FPS static glass on battery and restores on AC (ignored on desktops)";
            cn["perf_batt_active_banner"] = "当前正在使用电池供电：已临时启用「低功耗 (30 FPS)」省电运行，插电后将自动恢复「{0}」（手动切档可立即解除）。";
            tw["perf_batt_active_banner"] = "目前正在使用電池供電：已暫時啟用「低功耗 (30 FPS)」省電執行，插電後將自動恢復「{0}」（手動切檔可立即解除）。";
            en["perf_batt_active_banner"] = "On battery: temporarily using Low Power (30 FPS). Will restore {0} on AC (click a tier to override now).";
            cn["perf_batt_bypassed_banner"] = "电池供电中 · 已按你的手动选择临时以「{0}」运行（下次重新拔电时恢复自动省电）。";
            tw["perf_batt_bypassed_banner"] = "電池供電中 · 已依你的手動選擇暫時以「{0}」執行（下次重新拔電時恢復自動省電）。";
            en["perf_batt_bypassed_banner"] = "On battery: overridden to run {0} for this session (auto low-power resumes next time you unplug).";
            cn["perf_batt_btn_override"] = "本次用「{0}」";
            tw["perf_batt_btn_override"] = "本次用「{0}」";
            en["perf_batt_btn_override"] = "Use {0} Now";
            cn["perf_batt_btn_resume_low"] = "恢复省电";
            tw["perf_batt_btn_resume_low"] = "恢復省電";
            en["perf_batt_btn_resume_low"] = "Resume Saver";

            cn["set_grp_display_title"] = "位置与显示器";
            tw["set_grp_display_title"] = "位置與顯示器";
            en["set_grp_display_title"] = "Position & Displays";
            cn["set_disp_summary"] = "已检测到 {0} 台显示器 · 主屏工作区 {1}×{2} DIP · 当前缩放 {3}%（切换单双屏或 125%/150% 缩放时将自动找回越界窗口）";
            tw["set_disp_summary"] = "已偵測到 {0} 台顯示器 · 主螢幕工作區 {1}×{2} DIP · 目前縮放 {3}%（切換單雙螢幕或 125%/150% 縮放時將自動找回越界視窗）";
            en["set_disp_summary"] = "Detected {0} display(s) - primary work area {1}x{2} DIP at {3}% scale (auto-recovers off-screen windows on display/DPI changes)";
            cn["tray_move_to_primary"] = "将组件移回主屏";
            tw["tray_move_to_primary"] = "將元件移回主螢幕";
            en["tray_move_to_primary"] = "Move Widgets to Primary Screen";

            cn["set_grp_lang_audio_title"] = "语言与音效";
            tw["set_grp_lang_audio_title"] = "語言與音效";
            en["set_grp_lang_audio_title"] = "Language & Audio";
            cn["set_audio_mute_title"] = "静音所有彩蛋与主题音效";
            tw["set_audio_mute_title"] = "靜音所有彩蛋與主題音效";
            en["set_audio_mute_title"] = "Mute all Easter-egg & theme sounds";
            cn["set_audio_mute_desc"] = "关闭后可静音奶娃语音与苦力怕/节日粒子合成音效";
            tw["set_audio_mute_desc"] = "開啟後將靜音奶娃語音與苦力怕/節日粒子合成音效";
            en["set_audio_mute_desc"] = "Silences voice clips and synthesized hero Easter-egg sound effects";
            cn["set_audio_vol_label"] = "主题与彩蛋音效音量";
            tw["set_audio_vol_label"] = "主題與彩蛋音效音量";
            en["set_audio_vol_label"] = "Effect & voice volume";

            cn["set_grp_startup_recovery_title"] = "启动、更新与桌面恢复";
            tw["set_grp_startup_recovery_title"] = "啟動、更新與桌面恢復";
            en["set_grp_startup_recovery_title"] = "Startup, Updates & Recovery";

            cn["set_app_custom_dock_draft_desc"] = "开启后此传送带保留独立外观，修改「全部传送带」时默认不会被覆盖（需点「应用」生效）";
            tw["set_app_custom_dock_draft_desc"] = "開啟後此傳送帶保留獨立外觀，修改「全部傳送帶」時預設不會被覆蓋（需點「套用」生效）";
            en["set_app_custom_dock_draft_desc"] = "Keep an independent style for this conveyor; global edits leave it intact unless explicitly overwritten";
            cn["set_app_custom_box_title"] = "为文件收纳箱启用独立样式";
            tw["set_app_custom_box_title"] = "為檔案收納箱啟用獨立樣式";
            en["set_app_custom_box_title"] = "Use independent style for FileBox";
            cn["set_app_custom_box_desc"] = "关闭后文件收纳箱将自动跟随全局样式（需点「应用」生效）";
            tw["set_app_custom_box_desc"] = "關閉後檔案收納箱將自動跟隨全域樣式（需點「套用」生效）";
            en["set_app_custom_box_desc"] = "Turn off to follow global appearance automatically (takes effect on Apply)";
            cn["set_app_overwrite_custom_chk"] = "同时覆盖已有独立样式的组件（共 {0} 个：{1}）";
            tw["set_app_overwrite_custom_chk"] = "同時覆蓋已有獨立樣式的元件（共 {0} 個：{1}）";
            en["set_app_overwrite_custom_chk"] = "Also overwrite widgets with custom styles ({0}: {1})";
            cn["set_preview_rec_draft_btn"] = "载入极简预设到预览";
            tw["set_preview_rec_draft_btn"] = "載入極簡預設到預覽";
            en["set_preview_rec_draft_btn"] = "Preview Minimal Preset";
            cn["set_grp_color_opacity"] = "颜色与透明度";
            tw["set_grp_color_opacity"] = "顏色與透明度";
            en["set_grp_color_opacity"] = "Color & Opacity";
            cn["set_follow_sys_title"] = "跟随系统浅色 / 深色外观";
            tw["set_follow_sys_title"] = "跟隨系統淺色 / 深色外觀";
            en["set_follow_sys_title"] = "Follow Windows light / dark theme";
            cn["set_follow_sys_desc"] = "自动读取系统模式（浅色→薰衣草淡紫，深色→曜石烟黑）；系统切换时仅读取已应用配置";
            tw["set_follow_sys_desc"] = "自動讀取系統模式（淺色→薰衣草淡紫，深色→曜石煙黑）；系統切換時僅讀取已套用設定";
            en["set_follow_sys_desc"] = "Matches Windows app theme automatically; background updates strictly read applied settings";
            cn["set_grp_border_size"] = "边框与尺寸";
            tw["set_grp_border_size"] = "邊框與尺寸";
            en["set_grp_border_size"] = "Border & Size";
            cn["set_grp_reflection"] = "倒影";
            tw["set_grp_reflection"] = "倒影";
            en["set_grp_reflection"] = "Reflection";
            cn["set_refl_capped_note"] = "提示：当前处于「{0}」性能档，你的倒影开关已保留，但运行时会抑制逐帧波纹以节省功耗。";
            tw["set_refl_capped_note"] = "提示：目前處於「{0}」效能檔，你的倒影開關已保留，但執行時會抑制逐格波紋以節省功耗。";
            en["set_refl_capped_note"] = "Note: Under {0} preset, your reflection toggle is preserved while dynamic wave ripples are suppressed to save power.";
            cn["set_grp_taskbar"] = "任务栏联动";
            tw["set_grp_taskbar"] = "工作列連動";
            en["set_grp_taskbar"] = "Taskbar Sync";
            cn["set_picker_draft_sub"] = "拖动或悬停将实时显示在桌面，点击设置页「应用」前不会写入配置";
            tw["set_picker_draft_sub"] = "拖曳或懸停將即時顯示在桌面，點擊設定頁「套用」前不會寫入設定";
            en["set_picker_draft_sub"] = "Drag or hover previews live on desktop; config stays unsaved until you click Apply";

            cn["set_grp_theme_basic"] = "基本主题设置";
            tw["set_grp_theme_basic"] = "基本主題設定";
            en["set_grp_theme_basic"] = "Basic Theme Settings";
            cn["set_grp_theme_downloaded"] = "已下载（内置离线主题）";
            tw["set_grp_theme_downloaded"] = "已下載（內建離線主題）";
            en["set_grp_theme_downloaded"] = "Downloaded (Built-in Offline Themes)";
            cn["set_theme_offline_meta"] = "离线可用 10 套官方主题 · 当前缓存：{0} 张精灵图 / {1} 项玻璃画刷（自动上限保护）";
            tw["set_theme_offline_meta"] = "離線可用 10 套官方主題 · 目前快取：{0} 張精靈圖 / {1} 項玻璃畫刷（自動上限保護）";
            en["set_theme_offline_meta"] = "10 offline themes ready - cache: {0} sprite(s) / {1} glass brush(es) (bounded)";
            cn["set_theme_my_layout_chk"] = "用我的布局预览";
            tw["set_theme_my_layout_chk"] = "用我的版面預覽";
            en["set_theme_my_layout_chk"] = "Preview with my icons";
            cn["set_theme_clear_cache"] = "清理预览缓存";
            tw["set_theme_clear_cache"] = "清理預覽快取";
            en["set_theme_clear_cache"] = "Clear Preview Cache";
            cn["set_theme_scope_auto"] = "按日期自动";
            tw["set_theme_scope_auto"] = "依日期自動";
            en["set_theme_scope_auto"] = "Auto schedule";
            cn["set_theme_scope_starry"] = "配色/边框/昼夜/粒子";
            tw["set_theme_scope_starry"] = "配色/邊框/晝夜/粒子";
            en["set_theme_scope_starry"] = "Color/Frame/Day-Night/FX";
            cn["set_theme_scope_hero"] = "配色/饰件/彩蛋动效";
            tw["set_theme_scope_hero"] = "配色/飾件/彩蛋動效";
            en["set_theme_scope_hero"] = "Color/Decor/Hero FX";
            cn["set_theme_scope_std"] = "配色/饰件/粒子";
            tw["set_theme_scope_std"] = "配色/飾件/粒子";
            en["set_theme_scope_std"] = "Color/Decor/Particles";
            cn["set_theme_scope_audio"] = "配色/饰件/语音包";
            tw["set_theme_scope_audio"] = "配色/飾件/語音包";
            en["set_theme_scope_audio"] = "Color/Decor/Voice";
            cn["set_theme_load_low"] = "轻负担";
            tw["set_theme_load_low"] = "輕負擔";
            en["set_theme_load_low"] = "Light";
            cn["set_theme_load_med"] = "中负担";
            tw["set_theme_load_med"] = "中負擔";
            en["set_theme_load_med"] = "Medium";
            cn["set_theme_load_high"] = "高动效";
            tw["set_theme_load_high"] = "高動效";
            en["set_theme_load_high"] = "Rich FX";
            cn["set_grp_theme_store"] = "主题商店";
            tw["set_grp_theme_store"] = "主題商店";
            en["set_grp_theme_store"] = "Theme Store";
            cn["set_store_phase3_title"] = "官方主题商店将在第 3 期上线";
            tw["set_store_phase3_title"] = "官方主題商店將於第 3 期上線";
            en["set_store_phase3_title"] = "Official Theme Store coming in Phase 3";
            cn["set_store_phase3_desc"] = "后续将通过 GitHub 官方 catalog.json 按需获取主题包（支持下载与应用分离、SHA-256 与路径安全校验、最低程序版本声明）。已升级用户的星空及全部内置主题将继续永久支持离线使用。";
            tw["set_store_phase3_desc"] = "後續將透過 GitHub 官方 catalog.json 按需取得主題包（支援下載與套用分離、SHA-256 與路徑安全校驗、最低程式版本宣告）。已升級使用者的星空及全部內建主題將繼續永久支援離線使用。";
            en["set_store_phase3_desc"] = "On-demand official theme packs hosted via GitHub catalog.json (separate download/apply, SHA-256 verification, version checks). Existing users' Starry and built-in themes remain offline-ready.";

            cn["menu_pin_item"] = "固定到左侧（翻页/滚动不动）";
            tw["menu_pin_item"] = "固定到左側（翻頁/捲動不動）";
            en["menu_pin_item"] = "Pin to left (stay fixed)";
            cn["menu_unpin_item"] = "取消固定";
            tw["menu_unpin_item"] = "取消固定";
            en["menu_unpin_item"] = "Unpin from left";
            cn["menu_undo_reorder"] = "撤销上次排序 (Ctrl+Z)";
            tw["menu_undo_reorder"] = "復原上次排序 (Ctrl+Z)";
            en["menu_undo_reorder"] = "Undo Last Reorder (Ctrl+Z)";
            cn["dock_reorder_undo_toast"] = "已调整顺序 · 点击撤销 (Ctrl+Z)";
            tw["dock_reorder_undo_toast"] = "已調整順序 · 點擊復原 (Ctrl+Z)";
            en["dock_reorder_undo_toast"] = "Order changed - Click to undo (Ctrl+Z)";

            // Phase 3: 7-Step Setup & Migration Wizard, Official Theme Store, and GitHub Star Prompt
            cn["set_grp_theme_downloaded"] = "已下载与内置离线主题";
            tw["set_grp_theme_downloaded"] = "已下載與內建離線主題";
            en["set_grp_theme_downloaded"] = "Downloaded & Built-in Offline Themes";

            cn["tray_setup_wizard"] = "安装 / 迁移向导…";
            tw["tray_setup_wizard"] = "安裝 / 遷移精靈…";
            en["tray_setup_wizard"] = "Setup / Migration Wizard...";
            cn["set_install_mode_installed_fmt"] = "当前运行模式：安装版（目录：{0}）";
            tw["set_install_mode_installed_fmt"] = "目前執行模式：安裝版（目錄：{0}）";
            en["set_install_mode_installed_fmt"] = "Current mode: Installed ({0})";
            cn["set_install_mode_portable_fmt"] = "当前运行模式：便携版（单文件离线直接运行，不强制写入程序目录）";
            tw["set_install_mode_portable_fmt"] = "目前執行模式：可攜版（單檔離線直接執行，不強制寫入程式目錄）";
            en["set_install_mode_portable_fmt"] = "Current mode: Portable (single-file offline run)";
            cn["set_theme_disk_meta"] = "已下载商店包 {0} 个（{1}）· 预览缓存 {2} · 内存缓存 {3} 图 / {4} 画刷";
            tw["set_theme_disk_meta"] = "已下載商店包 {0} 個（{1}）· 預覽快取 {2} · 記憶體快取 {3} 圖 / {4} 畫刷";
            en["set_theme_disk_meta"] = "{0} store pack(s) ({1}) - Preview cache {2} - Memory: {3} sprite(s) / {4} brush(es)";

            // Star reminder dialog & manual entry
            cn["star_dlg_title"] = "支持琉璃桌面 · GlassDesk";
            tw["star_dlg_title"] = "支持琉璃桌面 · GlassDesk";
            en["star_dlg_title"] = "Support GlassDesk";
            cn["star_dlg_h1_install"] = "琉璃桌面已准备就绪！";
            tw["star_dlg_h1_install"] = "琉璃桌面已準備就緒！";
            en["star_dlg_h1_install"] = "GlassDesk is ready to go!";
            cn["star_dlg_h1_milestone"] = "感谢陪伴！你已使用琉璃桌面达 {0} 次";
            tw["star_dlg_h1_milestone"] = "感謝陪伴！你已使用琉璃桌面達 {0} 次";
            en["star_dlg_h1_milestone"] = "Thank you! You have launched GlassDesk {0} times";
            cn["star_dlg_sub"] = "如果它让你的桌面更清爽顺手，欢迎前往 GitHub 主页点一颗 Star 支持开源作者。";
            tw["star_dlg_sub"] = "如果它讓你的桌面更清爽順手，歡迎前往 GitHub 主頁點一顆 Star 支持開源作者。";
            en["star_dlg_sub"] = "If GlassDesk keeps your desktop clean and pleasant, consider starring the repository on GitHub.";
            cn["star_dlg_privacy"] = "说明：仅在本地保存你的选择，不会自动联网打卡，也不会上报任何隐私或使用统计。";
            tw["star_dlg_privacy"] = "說明：僅在本機儲存你的選擇，不會自動連線打卡，也不會回報任何隱私或使用統計。";
            en["star_dlg_privacy"] = "Privacy: Your choice is stored locally only. Zero telemetry or tracking is ever sent.";
            cn["star_dlg_copied_fallback"] = "未能自动唤起浏览器，已将项目地址复制到剪贴板，你可以手动粘贴打开。";
            tw["star_dlg_copied_fallback"] = "未能自動喚起瀏覽器，已將專案網址複製到剪貼簿，你可以手動貼上開啟。";
            en["star_dlg_copied_fallback"] = "Could not launch your browser; the repository URL has been copied to your clipboard.";
            cn["star_dlg_manual_fallback"] = "请手动在浏览器打开：{0}";
            tw["star_dlg_manual_fallback"] = "請手動在瀏覽器開啟：{0}";
            en["star_dlg_manual_fallback"] = "Please open manually in your browser: {0}";
            cn["star_btn_github"] = "前往 GitHub 点 Star";
            tw["star_btn_github"] = "前往 GitHub 點 Star";
            en["star_btn_github"] = "Star on GitHub";
            cn["star_btn_later"] = "下次再说";
            tw["star_btn_later"] = "下次再說";
            en["star_btn_later"] = "Maybe Later";
            cn["star_btn_never"] = "不再提示";
            tw["star_btn_never"] = "不再提示";
            en["star_btn_never"] = "Don't Ask Again";
            cn["star_btn_copy_link"] = "复制项目地址";
            tw["star_btn_copy_link"] = "複製專案網址";
            en["star_btn_copy_link"] = "Copy Repo Link";
            cn["star_copied_short"] = "已复制到剪贴板";
            tw["star_copied_short"] = "已複製到剪貼簿";
            en["star_copied_short"] = "Copied to clipboard";

            // 7-Step Setup & Migration Wizard
            cn["setup_win_title"] = "琉璃桌面 · 安装与配置向导";
            tw["setup_win_title"] = "琉璃桌面 · 安裝與設定精靈";
            en["setup_win_title"] = "GlassDesk Setup & Migration Wizard";
            cn["setup_brand_title"] = "琉璃桌面";
            tw["setup_brand_title"] = "琉璃桌面";
            en["setup_brand_title"] = "GlassDesk";
            cn["setup_brand_upgrade"] = "{0} · 保留旧配置升级";
            tw["setup_brand_upgrade"] = "{0} · 保留舊設定升級";
            en["setup_brand_upgrade"] = "{0} - Upgrade (Keep Settings)";
            cn["setup_brand_fresh"] = "{0} · 首次配置向导";
            tw["setup_brand_fresh"] = "{0} · 初次設定精靈";
            en["setup_brand_fresh"] = "{0} - First-Time Setup";
            cn["setup_side_safe_note"] = "安全承诺：程序未校验通过前不会改动桌面、任务栏或启动项；每步草稿自动保留。";
            tw["setup_side_safe_note"] = "安全承諾：程式未校驗通過前不會改動桌面、工作列或啟動項；每步草稿自動保留。";
            en["setup_side_safe_note"] = "Safety: Desktop, taskbar, and startup stay untouched until verification succeeds.";

            cn["setup_step1_title"] = "安装位置";
            tw["setup_step1_title"] = "安裝位置";
            en["setup_step1_title"] = "Install Location";
            cn["setup_step1_sub"] = "选择安装版或便携离线运行。推荐安装与自定义安装共用同一份配置草稿。";
            tw["setup_step1_sub"] = "選擇安裝版或可攜離線執行。推薦安裝與自訂安裝共用同一份設定草稿。";
            en["setup_step1_sub"] = "Choose Installed or Portable offline mode. Recommended and Custom flows share one draft.";
            cn["setup_step2_title"] = "桌面快捷方式";
            tw["setup_step2_title"] = "桌面捷徑";
            en["setup_step2_title"] = "Desktop Shortcuts";
            cn["setup_step2_sub"] = "默认保留桌面图标并导入传送带；可展开逐项勾选，并单独决定是否自动收纳新增项。";
            tw["setup_step2_sub"] = "預設保留桌面圖示並匯入傳送帶；可展開逐項勾選，並單獨決定是否自動收納新增項。";
            en["setup_step2_sub"] = "Default keeps icons on desktop while importing. Expand to cherry-pick shortcuts.";
            cn["setup_step3_title"] = "开机启动";
            tw["setup_step3_title"] = "開機啟動";
            en["setup_step3_title"] = "Startup";
            cn["setup_step3_sub"] = "新安装默认关闭开机启动，升级安装自动继承你此前的选择。";
            tw["setup_step3_sub"] = "新安裝預設關閉開機啟動，升級安裝自動繼承你先前的選擇。";
            en["setup_step3_sub"] = "Off by default for new installs; upgrades inherit your existing startup setting.";
            cn["setup_step4_title"] = "布局与收纳箱";
            tw["setup_step4_title"] = "版面與收納箱";
            en["setup_step4_title"] = "Layout & FileBox";
            cn["setup_step4_sub"] = "对比循环滚动与分页演示，并选择文件收纳箱显示方式与实际存储目录。";
            tw["setup_step4_sub"] = "對比循環捲動與分頁示範，並選擇檔案收納箱顯示方式與實際儲存目錄。";
            en["setup_step4_sub"] = "Compare loop vs paged demos and configure FileBox display mode and storage folder.";
            cn["setup_step5_title"] = "性能档位";
            tw["setup_step5_title"] = "效能檔位";
            en["setup_step5_title"] = "Performance";
            cn["setup_step5_sub"] = "推荐选择中性能（60 FPS）；安装完成后可随时在设置页微调。";
            tw["setup_step5_sub"] = "推薦選擇中效能（60 FPS）；安裝完成後可隨時在設定頁微調。";
            en["setup_step5_sub"] = "Balanced (60 FPS) is recommended; you can fine-tune any preset later in Settings.";
            cn["setup_step6_title"] = "外观样式";
            tw["setup_step6_title"] = "外觀樣式";
            en["setup_step6_title"] = "Appearance";
            cn["setup_step6_sub"] = "默认跟随系统浅/深色模式，并支持实时浅/深色壁纸预览。";
            tw["setup_step6_sub"] = "預設跟隨系統淺/深色模式，並支援即時淺/深色桌布預覽。";
            en["setup_step6_sub"] = "Defaults to following Windows theme with live light/dark wallpaper preview.";
            cn["setup_step7_title"] = "确认与安装";
            tw["setup_step7_title"] = "確認與安裝";
            en["setup_step7_title"] = "Review & Install";
            cn["setup_step7_sub"] = "核对即将生效的变更摘要；你可以随时返回任意步骤修改。";
            tw["setup_step7_sub"] = "核對即將生效的變更摘要；你可以隨時返回任意步驟修改。";
            en["setup_step7_sub"] = "Review your summary before applying. You may return to any step to adjust settings.";

            cn["setup_btn_back"] = "上一步";
            tw["setup_btn_back"] = "上一步";
            en["setup_btn_back"] = "Back";
            cn["setup_btn_custom_flow"] = "自定义安装（逐步设置）";
            tw["setup_btn_custom_flow"] = "自訂安裝（逐步設定）";
            en["setup_btn_custom_flow"] = "Custom Setup";
            cn["setup_btn_recommended_flow"] = "推荐安装（跳至摘要）";
            tw["setup_btn_recommended_flow"] = "推薦安裝（跳至摘要）";
            en["setup_btn_recommended_flow"] = "Recommended (Summary)";
            cn["setup_btn_jump_summary"] = "跳至摘要";
            tw["setup_btn_jump_summary"] = "跳至摘要";
            en["setup_btn_jump_summary"] = "Skip to Summary";
            cn["setup_btn_next"] = "下一步";
            tw["setup_btn_next"] = "下一步";
            en["setup_btn_next"] = "Next";
            cn["setup_btn_edit_back"] = "返回修改";
            tw["setup_btn_edit_back"] = "返回修改";
            en["setup_btn_edit_back"] = "Edit Choices";
            cn["setup_btn_install_now"] = "验证并安装";
            tw["setup_btn_install_now"] = "驗證並安裝";
            en["setup_btn_install_now"] = "Verify & Install";
            cn["setup_btn_finish_portable"] = "完成配置并启动";
            tw["setup_btn_finish_portable"] = "完成設定並啟動";
            en["setup_btn_finish_portable"] = "Finish & Launch";

            cn["setup_footer_installed"] = "安装目标：{0}";
            tw["setup_footer_installed"] = "安裝目標：{0}";
            en["setup_footer_installed"] = "Install path: {0}";
            cn["setup_footer_portable"] = "便携版离线运行（不复制程序文件）";
            tw["setup_footer_portable"] = "可攜版離線執行（不複製程式檔案）";
            en["setup_footer_portable"] = "Portable offline run (no binary copy)";

            cn["setup_s1_mode_card"] = "运行形态";
            tw["setup_s1_mode_card"] = "執行形態";
            en["setup_s1_mode_card"] = "Edition Mode";
            cn["setup_s1_installed_title"] = "安装版（推荐）";
            tw["setup_s1_installed_title"] = "安裝版（推薦）";
            en["setup_s1_installed_title"] = "Installed Edition (Recommended)";
            cn["setup_s1_installed_desc"] = "安装到当前用户应用目录，支持开始菜单入口、标准卸载入口与平滑升级。";
            tw["setup_s1_installed_desc"] = "安裝到目前使用者應用目錄，支援開始功能表入口、標準解除安裝入口與平滑升級。";
            en["setup_s1_installed_desc"] = "Installs into your per-user Apps folder with Start Menu, Uninstall entry, and clean upgrades.";
            cn["setup_s1_portable_title"] = "便携版（离线运行）";
            tw["setup_s1_portable_title"] = "可攜版（離線執行）";
            en["setup_s1_portable_title"] = "Portable Edition (Offline)";
            cn["setup_s1_portable_desc"] = "直接从当前位置离线运行，不复制程序文件，不写系统卸载项。";
            tw["setup_s1_portable_desc"] = "直接從目前位置離線執行，不複製程式檔案，不寫入系統解除安裝項。";
            en["setup_s1_portable_desc"] = "Run directly offline from the current folder without copying binaries.";
            cn["setup_s1_path_card"] = "安装目录（仅使用当前用户可写路径）";
            tw["setup_s1_path_card"] = "安裝目錄（僅使用目前使用者可寫路徑）";
            en["setup_s1_path_card"] = "Install Directory (Per-User Writable Path)";
            cn["setup_s1_browse"] = "浏览…";
            tw["setup_s1_browse"] = "瀏覽…";
            en["setup_s1_browse"] = "Browse...";
            cn["setup_s1_path_ok_space"] = "目录可写 · 磁盘可用空间：{0}";
            tw["setup_s1_path_ok_space"] = "目錄可寫 · 磁碟可用空間：{0}";
            en["setup_s1_path_ok_space"] = "Writable folder - Available space: {0}";
            cn["setup_s1_path_ok"] = "目录验证通过，可安全写入。";
            tw["setup_s1_path_ok"] = "目錄驗證通過，可安全寫入。";
            en["setup_s1_path_ok"] = "Folder verified and writable.";
            cn["setup_s1_portable_info_title"] = "当前便携运行路径";
            tw["setup_s1_portable_info_title"] = "目前可攜執行路徑";
            en["setup_s1_portable_info_title"] = "Current Portable Path";
            cn["setup_s1_portable_info_body"] = "当前程序位置：{0}\n配置与托管快捷方式副本保存在当前用户 AppData 目录，离线也可正常使用。";
            tw["setup_s1_portable_info_body"] = "目前程式位置：{0}\n設定與託管捷徑副本儲存在目前使用者 AppData 目錄，離線也可正常使用。";
            en["setup_s1_portable_info_body"] = "Executable: {0}\nSettings and managed shortcut backups stay in your user AppData folder and work offline.";
            cn["setup_s1_upgrade_keep_note"] = "检测到已有配置（{0} 条传送带 · 收纳箱：{1}）：升级将自动保留多条传送带顺序、独立样式、原快捷方式记录与主题，不会重复导入。";
            tw["setup_s1_upgrade_keep_note"] = "偵測到已有設定（{0} 條傳送帶 · 收納箱：{1}）：升級將自動保留多條傳送帶順序、獨立樣式、原捷徑記錄與主題，不會重複匯入。";
            en["setup_s1_upgrade_keep_note"] = "Existing configuration detected ({0} conveyor(s), FileBox: {1}): upgrade preserves layout, custom styles, shortcut records, and themes without duplicate imports.";

            cn["setup_s2_mode_card"] = "桌面快捷方式处理方式";
            tw["setup_s2_mode_card"] = "桌面捷徑處理方式";
            en["setup_s2_mode_card"] = "Desktop Shortcut Handling";
            cn["setup_s2_keep_title"] = "保留桌面并导入（默认）";
            tw["setup_s2_keep_title"] = "保留桌面並匯入（預設）";
            en["setup_s2_keep_title"] = "Keep on Desktop & Import (Default)";
            cn["setup_s2_keep_desc"] = "复制快捷方式入口到传送带，同时桌面图标原封不动。";
            tw["setup_s2_keep_desc"] = "複製捷徑入口到傳送帶，同時桌面圖示原封不動。";
            en["setup_s2_keep_desc"] = "Adds shortcuts to Conveyor while keeping every icon untouched on your desktop.";
            cn["setup_s2_move_title"] = "仅在传送带显示（安全收纳）";
            tw["setup_s2_move_title"] = "僅在傳送帶顯示（安全收納）";
            en["setup_s2_move_title"] = "Show in Conveyor Only (Safe Collect)";
            cn["setup_s2_move_desc"] = "校验副本可用后移出桌面，普通文件与文件夹绝不触碰，随时可一键还原。";
            tw["setup_s2_move_desc"] = "校驗副本可用後移出桌面，普通檔案與資料夾絕不觸碰，隨時可一鍵還原。";
            en["setup_s2_move_desc"] = "Moves verified shortcuts off desktop while skipping normal files/folders; always restorable.";
            cn["setup_s2_skip_title"] = "暂不导入";
            tw["setup_s2_skip_title"] = "暫不匯入";
            en["setup_s2_skip_title"] = "Do Not Import Yet";
            cn["setup_s2_skip_desc"] = "保持桌面与现有传送带清单不变，后续可随时拖入应用或重新运行导入。";
            tw["setup_s2_skip_desc"] = "保持桌面與現有傳送帶清單不變，後續可隨時拖入應用或重新執行匯入。";
            en["setup_s2_skip_desc"] = "Leave desktop and conveyor list untouched; drag apps in or import anytime later.";
            cn["setup_s2_list_title"] = "桌面快捷方式清单（已选 {0} / {1}）";
            tw["setup_s2_list_title"] = "桌面捷徑清單（已選 {0} / {1}）";
            en["setup_s2_list_title"] = "Desktop Shortcuts ({0} / {1} selected)";
            cn["setup_s2_list_empty"] = "当前未扫描到可导入的桌面快捷方式（普通文件与文件夹已自动跳过）。";
            tw["setup_s2_list_empty"] = "目前未掃描到可匯入的桌面捷徑（普通檔案與資料夾已自動略過）。";
            en["setup_s2_list_empty"] = "No desktop shortcuts found to import (regular files and folders are automatically skipped).";
            cn["setup_s2_expand_hdr"] = "展开逐项勾选快捷方式（已选 {0} / {1}，公共桌面项默认不勾选）";
            tw["setup_s2_expand_hdr"] = "展開逐項勾選捷徑（已選 {0} / {1}，公用桌面項預設不勾選）";
            en["setup_s2_expand_hdr"] = "Expand to cherry-pick shortcuts ({0} / {1} selected; Public Desktop unchecked by default)";
            cn["wizard_pub_badge"] = "公共桌面";
            tw["wizard_pub_badge"] = "公用桌面";
            en["wizard_pub_badge"] = "Public Desktop";
            cn["setup_s2_extra_card"] = "后续自动收纳与快捷入口";
            tw["setup_s2_extra_card"] = "後續自動收納與捷徑入口";
            en["setup_s2_extra_card"] = "Future Auto-Collect & App Entries";
            cn["setup_s2_auto_collect"] = "以后自动收纳桌面新增的快捷方式（默认关闭，仅收纳明确受支持的快捷方式）";
            tw["setup_s2_auto_collect"] = "以後自動收納桌面新增的捷徑（預設關閉，僅收納明確受支援的捷徑）";
            en["setup_s2_auto_collect"] = "Automatically collect newly added desktop shortcuts later (off by default)";
            cn["setup_s2_create_entry"] = "创建琉璃桌面快捷入口（桌面）";
            tw["setup_s2_create_entry"] = "建立琉璃桌面捷徑入口（桌面）";
            en["setup_s2_create_entry"] = "Create GlassDesk desktop shortcut";
            cn["setup_s2_create_startmenu"] = "创建开始菜单快捷方式";
            tw["setup_s2_create_startmenu"] = "建立開始功能表捷徑";
            en["setup_s2_create_startmenu"] = "Create Start Menu shortcut";

            cn["setup_s3_card"] = "开机启动选项";
            tw["setup_s3_card"] = "開機啟動選項";
            en["setup_s3_card"] = "Startup Behavior";
            cn["setup_s3_enable_title"] = "随 Windows 自动启动琉璃桌面";
            tw["setup_s3_enable_title"] = "隨 Windows 自動啟動琉璃桌面";
            en["setup_s3_enable_title"] = "Start GlassDesk with Windows";
            cn["setup_s3_fresh_hint"] = "新安装默认关闭；仅创建当前用户自启项，卸载时自动清理。";
            tw["setup_s3_fresh_hint"] = "新安裝預設關閉；僅建立目前使用者自啟項，解除安裝時自動清理。";
            en["setup_s3_fresh_hint"] = "Off by default on fresh installs; creates a per-user entry removed cleanly on uninstall.";
            cn["setup_s3_upgrade_hint"] = "已自动继承你当前系统的开机启动设置，可在此调整。";
            tw["setup_s3_upgrade_hint"] = "已自動繼承你目前系統的開機啟動設定，可在此調整。";
            en["setup_s3_upgrade_hint"] = "Inherited from your existing startup setting; adjust if needed.";
            cn["setup_s3_expand_title"] = "开机自启后自动展开组件";
            tw["setup_s3_expand_title"] = "開機自啟後自動展開元件";
            en["setup_s3_expand_title"] = "Expand widgets automatically on autostart";
            cn["setup_s3_expand_desc"] = "关闭后，随系统静默自启时传送带与收纳箱将折叠在屏幕边缘，不打扰桌面。";
            tw["setup_s3_expand_desc"] = "關閉後，隨系統靜默自啟時傳送帶與收納箱將摺疊在螢幕邊緣，不打擾桌面。";
            en["setup_s3_expand_desc"] = "When disabled, silent autostart keeps conveyor and FileBox folded at screen edges.";

            cn["setup_s4_scroll_card"] = "传送带滚动方式（实时模拟演示）";
            tw["setup_s4_scroll_card"] = "傳送帶捲動方式（即時模擬示範）";
            en["setup_s4_scroll_card"] = "Conveyor Scroll Style (Live Demo)";
            cn["setup_s4_loop_title"] = "循环滚动";
            tw["setup_s4_loop_title"] = "循環捲動";
            en["setup_s4_loop_title"] = "Loop Scrolling";
            cn["setup_s4_loop_desc"] = "图标缓慢匀速循环展示，悬停自动暂停，适合多应用浏览。";
            tw["setup_s4_loop_desc"] = "圖示緩慢勻速循環展示，懸停自動暫停，適合多應用瀏覽。";
            en["setup_s4_loop_desc"] = "Smooth continuous icon loop that pauses automatically on hover.";
            cn["setup_s4_paged_title"] = "分页模式";
            tw["setup_s4_paged_title"] = "分頁模式";
            en["setup_s4_paged_title"] = "Paged Mode";
            cn["setup_s4_paged_desc"] = "图标静止排版，通过滚轮或翻页按钮清晰切换页面（固定项不动）。";
            tw["setup_s4_paged_desc"] = "圖示靜止排版，透過滾輪或翻頁按鈕清晰切換頁面（固定項不動）。";
            en["setup_s4_paged_desc"] = "Static icon layout with wheel/button paging (pinned apps stay anchored).";
            cn["setup_s4_box_card"] = "文件收纳箱形态与存储目录";
            tw["setup_s4_box_card"] = "檔案收納箱形態與儲存目錄";
            en["setup_s4_box_card"] = "FileBox Mode & Storage Folder";
            cn["setup_s4_box_drawer"] = "侧边抽屉（推荐）";
            tw["setup_s4_box_drawer"] = "側邊抽屜（推薦）";
            en["setup_s4_box_drawer"] = "Side Drawer (Rec)";
            cn["setup_s4_box_drawer_desc"] = "贴边折叠隐藏，点击或拖入文件自动滑出。";
            tw["setup_s4_box_drawer_desc"] = "貼邊摺疊隱藏，點擊或拖入檔案自動滑出。";
            en["setup_s4_box_drawer_desc"] = "Tucks at screen edge and opens on click or file drag.";
            cn["setup_s4_box_pinned"] = "桌面常驻";
            tw["setup_s4_box_pinned"] = "桌面常駐";
            en["setup_s4_box_pinned"] = "Always Visible";
            cn["setup_s4_box_pinned_desc"] = "作为 3×3 玻璃卡片常驻桌面，随手存取。";
            tw["setup_s4_box_pinned_desc"] = "作為 3×3 玻璃卡片常駐桌面，隨手存取。";
            en["setup_s4_box_pinned_desc"] = "Stays open as a 3x3 glass card on the desktop.";
            cn["setup_s4_box_off"] = "暂关闭";
            tw["setup_s4_box_off"] = "暫關閉";
            en["setup_s4_box_off"] = "Hidden";
            cn["setup_s4_box_off_desc"] = "不显示收纳箱窗口，以后可随时开启。";
            tw["setup_s4_box_off_desc"] = "不顯示收納箱視窗，以後可隨時開啟。";
            en["setup_s4_box_off_desc"] = "Hides the FileBox widget; enable anytime in Settings.";
            cn["setup_s4_box_safe_note"] = "安全提示：上方路径为真实文件存放目录，关闭或卸载收纳箱组件绝不会删除其中的任何文件。";
            tw["setup_s4_box_safe_note"] = "安全提示：上方路徑為真實檔案存放目錄，關閉或解除安裝收納箱元件絕不會刪除其中的任何檔案。";
            en["setup_s4_box_safe_note"] = "Safe: Files remain untouched in this real folder even if you hide FileBox or uninstall.";

            cn["setup_s5_card"] = "选择运行性能档位";
            tw["setup_s5_card"] = "選擇執行效能檔位";
            en["setup_s5_card"] = "Choose Performance Preset";
            cn["setup_recommended_tag"] = "推荐";
            tw["setup_recommended_tag"] = "推薦";
            en["setup_recommended_tag"] = "Recommended";
            cn["setup_s5_later_hint"] = "所有档位在桌面静止无活动动画时均自动休眠停绘；完成后可随时在设置页更改或自定义帧率。";
            tw["setup_s5_later_hint"] = "所有檔位在桌面靜止無活動動畫時均自動休眠停繪；完成後可隨時在設定頁更改或自訂影格率。";
            en["setup_s5_later_hint"] = "All tiers stop redrawing when idle; you can switch tiers or customize FPS anytime later.";

            cn["setup_s6_preview_card"] = "外观实时预览";
            tw["setup_s6_preview_card"] = "外觀即時預覽";
            en["setup_s6_preview_card"] = "Live Style Preview";
            cn["setup_s6_choices_card"] = "选择初始样式";
            tw["setup_s6_choices_card"] = "選擇初始樣式";
            en["setup_s6_choices_card"] = "Choose Initial Style";
            cn["setup_s6_keep_title"] = "保留当前已有样式与主题";
            tw["setup_s6_keep_title"] = "保留目前已有樣式與主題";
            en["setup_s6_keep_title"] = "Keep Existing Style & Theme";
            cn["setup_s6_keep_desc"] = "完全保留你旧版中的配色、独立样式与星空/节日主题（离线直接可用）。";
            tw["setup_s6_keep_desc"] = "完全保留你舊版中的配色、獨立樣式與星空/節日主題（離線直接可用）。";
            en["setup_s6_keep_desc"] = "Preserves your current palette, independent widget styles, and Starry/Festival theme offline.";
            cn["setup_s6_sys_title"] = "跟随系统外观（默认）";
            tw["setup_s6_sys_title"] = "跟隨系統外觀（預設）";
            en["setup_s6_sys_title"] = "Follow System Theme (Default)";
            cn["setup_s6_sys_desc"] = "自动匹配 Windows 浅色与深色模式，液态玻璃通透清爽。";
            tw["setup_s6_sys_desc"] = "自動匹配 Windows 淺色與深色模式，液態玻璃通透清爽。";
            en["setup_s6_sys_desc"] = "Automatically matches Windows light/dark theme with crisp liquid glass.";
            cn["setup_s6_liquid_title"] = "极简液态淡紫";
            tw["setup_s6_liquid_title"] = "極簡液態淡紫";
            en["setup_s6_liquid_title"] = "Minimal Liquid Lavender";
            cn["setup_s6_liquid_desc"] = "琉璃经典 27% 淡紫液态折射玻璃，百搭各类壁纸。";
            tw["setup_s6_liquid_desc"] = "琉璃經典 27% 淡紫液態折射玻璃，百搭各類桌布。";
            en["setup_s6_liquid_desc"] = "Signature 27% lavender liquid glass that fits any wallpaper.";
            cn["setup_s6_sakura_title"] = "樱花磨砂花边";
            tw["setup_s6_sakura_title"] = "櫻花磨砂花邊";
            en["setup_s6_sakura_title"] = "Sakura Frosted Lace";
            cn["setup_s6_sakura_desc"] = "温柔樱花粉磨砂质感搭配细腻花瓣蕾丝描边。";
            tw["setup_s6_sakura_desc"] = "溫柔櫻花粉磨砂質感搭配細膩花瓣蕾絲描邊。";
            en["setup_s6_sakura_desc"] = "Soft sakura frosted glass framed with delicate petal lace.";
            cn["setup_s6_obsidian_title"] = "曜石深空玻璃";
            tw["setup_s6_obsidian_title"] = "曜石深空玻璃";
            en["setup_s6_obsidian_title"] = "Obsidian Dark Glass";
            cn["setup_s6_obsidian_desc"] = "低反射曜石烟黑质感，夜间与暗色桌面视觉舒适。";
            tw["setup_s6_obsidian_desc"] = "低反射曜石煙黑質感，夜間與暗色桌面視覺舒適。";
            en["setup_s6_obsidian_desc"] = "Deep smoky obsidian glass designed for dark setups and night work.";
            cn["setup_s6_starry_title"] = "星空昼夜（离线内置）";
            tw["setup_s6_starry_title"] = "星空晝夜（離線內建）";
            en["setup_s6_starry_title"] = "Starry Day & Night (Offline)";
            cn["setup_s6_starry_desc"] = "白昼星盘切角与暗夜深空流星自动随本地时间切换。";
            tw["setup_s6_starry_desc"] = "白晝星盤切角與暗夜深空流星自動隨本地時間切換。";
            en["setup_s6_starry_desc"] = "Astrolabe daytime frame and starry meteor night switching automatically by time.";

            cn["setup_s7_summary_card"] = "即将生效的配置摘要";
            tw["setup_s7_summary_card"] = "即將生效的設定摘要";
            en["setup_s7_summary_card"] = "Change Summary";
            cn["setup_s7_row_mode"] = "运行与安装位置";
            tw["setup_s7_row_mode"] = "執行與安裝位置";
            en["setup_s7_row_mode"] = "Mode & Path";
            cn["setup_s7_val_installed"] = "安装版 → {0}";
            tw["setup_s7_val_installed"] = "安裝版 → {0}";
            en["setup_s7_val_installed"] = "Installed -> {0}";
            cn["setup_s7_val_portable"] = "便携版（当前目录离线运行）";
            tw["setup_s7_val_portable"] = "可攜版（目前目錄離線執行）";
            en["setup_s7_val_portable"] = "Portable (offline in current folder)";
            cn["setup_s7_row_shortcuts"] = "桌面快捷方式";
            tw["setup_s7_row_shortcuts"] = "桌面捷徑";
            en["setup_s7_row_shortcuts"] = "Shortcuts";
            cn["setup_s7_val_shortcuts"] = "导入 {0} 项（{1}）· 以后自动收纳新增：{2}";
            tw["setup_s7_val_shortcuts"] = "匯入 {0} 項（{1}）· 以後自動收納新增：{2}";
            en["setup_s7_val_shortcuts"] = "Import {0} ({1}) - Auto-collect new later: {2}";
            cn["setup_yes"] = "开启";
            tw["setup_yes"] = "開啟";
            en["setup_yes"] = "On";
            cn["setup_no"] = "关闭";
            tw["setup_no"] = "關閉";
            en["setup_no"] = "Off";
            cn["setup_s7_row_startup"] = "开机启动";
            tw["setup_s7_row_startup"] = "開機啟動";
            en["setup_s7_row_startup"] = "Startup";
            cn["setup_s7_boot_expand"] = "启动后展开";
            tw["setup_s7_boot_expand"] = "啟動後展開";
            en["setup_s7_boot_expand"] = "Expand on boot";
            cn["setup_s7_boot_fold"] = "启动后折叠贴边";
            tw["setup_s7_boot_fold"] = "啟動後摺疊貼邊";
            en["setup_s7_boot_fold"] = "Stay folded on boot";
            cn["setup_s7_row_layout"] = "布局与收纳箱";
            tw["setup_s7_row_layout"] = "版面與收納箱";
            en["setup_s7_row_layout"] = "Layout & Box";
            cn["setup_s7_row_perf_style"] = "性能与外观";
            tw["setup_s7_row_perf_style"] = "效能與外觀";
            en["setup_s7_row_perf_style"] = "Perf & Style";
            cn["setup_s7_row_size"] = "预计写入体积";
            tw["setup_s7_row_size"] = "預計寫入體積";
            en["setup_s7_row_size"] = "Estimated Size";
            cn["setup_s7_size_zero"] = "0 KB（便携模式不复制主程序）";
            tw["setup_s7_size_zero"] = "0 KB（可攜模式不複製主程式）";
            en["setup_s7_size_zero"] = "0 KB (Portable mode copies no binary)";
            cn["setup_s7_atomic_note"] = "原子校验保护：仅在主程序复制、PE 格式与 SHA-256 校验全部通过后，才会更新快捷方式、启动项与配置。若中断或取消，桌面与任务栏保持原样，可随时重试。";
            tw["setup_s7_atomic_note"] = "原子校驗保護：僅在主程式複製、PE 格式與 SHA-256 校驗全部通過後，才會更新捷徑、啟動項與設定。若中斷或取消，桌面與工作列保持原樣，可隨時重試。";
            en["setup_s7_atomic_note"] = "Atomic safety: Desktop, startup, and config are modified ONLY after binary copy, PE header, and SHA-256 verification succeed. Failures or cancellations leave your desktop untouched.";

            cn["setup_prog_check"] = "正在校验目标路径权限…";
            tw["setup_prog_check"] = "正在校驗目標路徑權限…";
            en["setup_prog_check"] = "Checking target folder permissions...";
            cn["setup_prog_copy"] = "正在安全暂存主程序…";
            tw["setup_prog_copy"] = "正在安全暫存主程式…";
            en["setup_prog_copy"] = "Staging application binary...";
            cn["setup_prog_verify"] = "正在校验 PE 文件头与 SHA-256 摘要…";
            tw["setup_prog_verify"] = "正在校驗 PE 檔案標頭與 SHA-256 摘要…";
            en["setup_prog_verify"] = "Verifying PE header and SHA-256 digest...";
            cn["setup_prog_apply"] = "校验通过，正在写入配置与桌面选项…";
            tw["setup_prog_apply"] = "校驗通過，正在寫入設定與桌面選項…";
            en["setup_prog_apply"] = "Verified! Applying settings and desktop options...";
            cn["setup_prog_done"] = "全部完成！";
            tw["setup_prog_done"] = "全部完成！";
            en["setup_prog_done"] = "All done!";
            cn["setup_prog_cancelling"] = "正在安全取消并清理暂存文件…";
            tw["setup_prog_cancelling"] = "正在安全取消並清理暫存檔案…";
            en["setup_prog_cancelling"] = "Cancelling safely and cleaning staging files...";

            cn["setup_err_path_empty"] = "安装路径不能为空，请选择一个可写目录。";
            tw["setup_err_path_empty"] = "安裝路徑不能為空，請選擇一個可寫目錄。";
            en["setup_err_path_empty"] = "Install path cannot be empty. Choose a writable folder.";
            cn["setup_err_path_invalid"] = "安装路径格式无效，请重新选择目录。";
            tw["setup_err_path_invalid"] = "安裝路徑格式無效，請重新選擇目錄。";
            en["setup_err_path_invalid"] = "Install path format is invalid. Please pick another folder.";
            cn["setup_err_drive_missing"] = "所选盘符或根目录不存在，请重新选择。";
            tw["setup_err_drive_missing"] = "所選磁碟機代號或根目錄不存在，請重新選擇。";
            en["setup_err_drive_missing"] = "Target drive does not exist. Please pick an available drive.";
            cn["setup_err_path_protected"] = "为保护系统安全，不能安装到 Windows 系统目录内。";
            tw["setup_err_path_protected"] = "為保護系統安全，不能安裝到 Windows 系統目錄內。";
            en["setup_err_path_protected"] = "Cannot install inside the Windows system directory.";
            cn["setup_err_path_unwritable"] = "当前账户对此目录没有写入权限，请选择用户目录或点击「浏览…」。";
            tw["setup_err_path_unwritable"] = "目前帳戶對此目錄沒有寫入權限，請選擇使用者目錄或點擊「瀏覽…」。";
            en["setup_err_path_unwritable"] = "Current user has no write permission here. Pick a writable user folder.";
            cn["setup_err_verify_missing"] = "暂存主程序缺失，已终止安装。";
            tw["setup_err_verify_missing"] = "暫存主程式缺失，已終止安裝。";
            en["setup_err_verify_missing"] = "Staged executable is missing; install aborted.";
            cn["setup_err_verify_corrupt"] = "暂存程序体积异常或损坏，已终止安装。";
            tw["setup_err_verify_corrupt"] = "暫存程式體積異常或損毀，已終止安裝。";
            en["setup_err_verify_corrupt"] = "Staged executable is truncated or corrupted.";
            cn["setup_err_verify_pe"] = "文件头校验失败（非有效 Windows 可执行程序）。";
            tw["setup_err_verify_pe"] = "檔案標頭校驗失敗（非有效 Windows 可執行程式）。";
            en["setup_err_verify_pe"] = "PE header check failed (not a valid Windows executable).";
            cn["setup_err_verify_hash"] = "SHA-256 校验不一致，已自动回滚。";
            tw["setup_err_verify_hash"] = "SHA-256 校驗不一致，已自動回滾。";
            en["setup_err_verify_hash"] = "SHA-256 verification mismatch; rolled back safely.";
            cn["setup_err_cancelled"] = "已取消安装。";
            tw["setup_err_cancelled"] = "已取消安裝。";
            en["setup_err_cancelled"] = "Installation cancelled.";
            cn["setup_err_src_missing"] = "无法读取当前运行的 GlassDesk.exe 源文件。";
            tw["setup_err_src_missing"] = "無法讀取目前執行的 GlassDesk.exe 來源檔案。";
            en["setup_err_src_missing"] = "Unable to read the source GlassDesk.exe binary.";
            cn["setup_err_rolled_back"] = "安装未完成：{0}\n桌面、任务栏和启动项均保持原样，草稿已保留，你可以排查后直接重试。";
            tw["setup_err_rolled_back"] = "安裝未完成：{0}\n桌面、工作列與啟動項均保持原樣，草稿已保留，你可以排查後直接重試。";
            en["setup_err_rolled_back"] = "Setup did not finish: {0}\nDesktop, taskbar, and startup remain untouched and your draft is preserved for retry.";

            // Official Theme Store strings
            cn["store_err_manifest_invalid"] = "主题包清单 manifest.json 无效或缺少必要字段。";
            tw["store_err_manifest_invalid"] = "主題包清單 manifest.json 無效或缺少必要欄位。";
            en["store_err_manifest_invalid"] = "Theme pack manifest.json is invalid or incomplete.";
            cn["store_err_pack_id_invalid"] = "主题包 ID 含非法字符，已被安全拦截。";
            tw["store_err_pack_id_invalid"] = "主題包 ID 含非法字元，已被安全攔截。";
            en["store_err_pack_id_invalid"] = "Theme pack ID contains invalid characters and was blocked.";
            cn["store_err_origin_blocked"] = "主题包来源不在官方受信任 HTTPS 白名单内，已拒绝下载。";
            tw["store_err_origin_blocked"] = "主題包來源不在官方受信任 HTTPS 白名單內，已拒絕下載。";
            en["store_err_origin_blocked"] = "Theme pack URL is outside the trusted HTTPS allowlist.";
            cn["store_err_zip_missing"] = "找不到已下载的主题压缩包。";
            tw["store_err_zip_missing"] = "找不到已下載的主題壓縮包。";
            en["store_err_zip_missing"] = "Downloaded theme archive was not found.";
            cn["store_err_path_escape"] = "检测到越界路径或目录穿越，已拦截安装。";
            tw["store_err_path_escape"] = "偵測到越界路徑或目錄穿越，已攔截安裝。";
            en["store_err_path_escape"] = "Path traversal detected and blocked.";
            cn["store_err_hash_mismatch"] = "主题包 SHA-256 校验失败，当前正在使用的主题不受影响。";
            tw["store_err_hash_mismatch"] = "主題包 SHA-256 校驗失敗，目前正在使用的主題不受影響。";
            en["store_err_hash_mismatch"] = "Theme pack SHA-256 verification failed; active theme unchanged.";
            cn["store_err_zip_limit"] = "主题包文件数量超过安全上限（最多 64 项）。";
            tw["store_err_zip_limit"] = "主題包檔案數量超過安全上限（最多 64 項）。";
            en["store_err_zip_limit"] = "Theme pack exceeds the safety limit of 64 entries.";
            cn["store_err_ext_blocked"] = "拦截到不受支持的文件类型：{0}（仅允许图片、音频与 JSON 配置）。";
            tw["store_err_ext_blocked"] = "攔截到不受支援的檔案類型：{0}（僅允許圖片、音訊與 JSON 設定）。";
            en["store_err_ext_blocked"] = "Blocked unsupported file type: {0} (images, audio, and JSON only).";
            cn["store_err_size_exceeded"] = "文件 {0} 超出单文件体积上限（4 MB）。";
            tw["store_err_size_exceeded"] = "檔案 {0} 超出單檔體積上限（4 MB）。";
            en["store_err_size_exceeded"] = "File {0} exceeds the 4 MB per-file size cap.";
            cn["store_err_total_size_exceeded"] = "主题包解压总体积超出安全上限（24 MB）。";
            tw["store_err_total_size_exceeded"] = "主題包解壓總體積超出安全上限（24 MB）。";
            en["store_err_total_size_exceeded"] = "Theme pack uncompressed size exceeds the 24 MB safety limit.";
            cn["store_err_manifest_missing"] = "主题压缩包缺少 manifest.json。";
            tw["store_err_manifest_missing"] = "主題壓縮包缺少 manifest.json。";
            en["store_err_manifest_missing"] = "Theme archive is missing manifest.json.";
            cn["store_err_zip_corrupt"] = "主题包压缩格式损坏，当前主题未受影响。";
            tw["store_err_zip_corrupt"] = "主題包壓縮格式損毀，目前主題未受影響。";
            en["store_err_zip_corrupt"] = "Theme archive is corrupted; current theme stays intact.";
            cn["store_err_img_invalid"] = "图片资源无法解码：{0}";
            tw["store_err_img_invalid"] = "圖片資源無法解碼：{0}";
            en["store_err_img_invalid"] = "Invalid or unreadable image asset: {0}";
            cn["store_err_img_too_large"] = "图片 {0} 尺寸超过 {1}px 安全上限。";
            tw["store_err_img_too_large"] = "圖片 {0} 尺寸超過 {1}px 安全上限。";
            en["store_err_img_too_large"] = "Image {0} exceeds the {1}px maximum dimension.";
            cn["store_err_incompatible"] = "该主题需要琉璃桌面 v{0} 或更高版本（当前 v{1}）。";
            tw["store_err_incompatible"] = "該主題需要琉璃桌面 v{0} 或更高版本（目前 v{1}）。";
            en["store_err_incompatible"] = "This theme requires GlassDesk v{0}+ (current: v{1}).";
            cn["store_err_cancelled"] = "已取消下载，当前主题未受影响。";
            tw["store_err_cancelled"] = "已取消下載，目前主題未受影響。";
            en["store_err_cancelled"] = "Download cancelled; active theme unchanged.";
            cn["store_err_network"] = "网络连接失败或超时，当前主题保持正常工作，请稍后重试。";
            tw["store_err_network"] = "網路連線失敗或逾時，目前主題保持正常運作，請稍後重試。";
            en["store_err_network"] = "Network error or timeout; active theme continues working.";

            cn["store_online_hint"] = "已连接 GitHub 官方主题目录（仅上架官方审核包；下载与应用分离，支持路径与内容校验）。";
            tw["store_online_hint"] = "已連線 GitHub 官方主題目錄（僅上架官方審核包；下載與套用分離，支援路徑與內容校驗）。";
            en["store_online_hint"] = "Connected to official GitHub catalog (download & apply separated, verified locally).";
            cn["store_offline_cached_hint"] = "当前处于离线模式：正显示上次缓存的官方目录，已下载与内置主题均可正常应用。";
            tw["store_offline_cached_hint"] = "目前處於離線模式：正顯示上次快取的官方目錄，已下載與內建主題均可正常套用。";
            en["store_offline_cached_hint"] = "Offline mode: showing cached official catalog. Downloaded and built-in themes work offline.";
            cn["store_offline_builtin_hint"] = "官方精选离线目录就绪（联网后可点「刷新商店」拉取 GitHub 最新上架主题）。";
            tw["store_offline_builtin_hint"] = "官方精選離線目錄就緒（連網後可點「重新整理商店」拉取 GitHub 最新上架主題）。";
            en["store_offline_builtin_hint"] = "Curated official offline catalog ready. Click Refresh when online to sync latest packs.";

            cn["store_del_confirm_title"] = "删除已下载的主题包";
            tw["store_del_confirm_title"] = "刪除已下載的主題包";
            en["store_del_confirm_title"] = "Delete Downloaded Theme";
            cn["store_del_confirm_msg"] = "确定要删除本地主题包「{0}」吗？以后可随时从主题商店重新下载。";
            tw["store_del_confirm_msg"] = "確定要刪除本機主題包「{0}」嗎？以後可隨時從主題商店重新下載。";
            en["store_del_confirm_msg"] = "Delete local theme pack \"{0}\"? You can re-download it anytime from the Store.";
            cn["store_del_in_use_msg"] = "主题「{0}」正在被以下组件使用：\n{1}\n\n删除前会先将这些组件安全切回默认极简样式，确认切换成功后再删除本地包。是否继续？";
            tw["store_del_in_use_msg"] = "主題「{0}」正在被以下元件使用：\n{1}\n\n刪除前會先將這些元件安全切回預設極簡樣式，確認切換成功後再刪除本機包。是否繼續？";
            en["store_del_in_use_msg"] = "Theme \"{0}\" is currently used by:\n{1}\n\nAffected widgets will be switched back to the default style first, and the pack will be deleted only after switching succeeds. Continue?";
            cn["store_del_done_msg"] = "已安全删除主题包「{0}」。";
            tw["store_del_done_msg"] = "已安全刪除主題包「{0}」。";
            en["store_del_done_msg"] = "Safely deleted theme pack \"{0}\".";

            cn["store_compat_ok"] = "兼容（需 v{0}+）";
            tw["store_compat_ok"] = "相容（需 v{0}+）";
            en["store_compat_ok"] = "Compatible (v{0}+)";
            cn["store_compat_fail"] = "需升级至 v{0}+";
            tw["store_compat_fail"] = "需升級至 v{0}+";
            en["store_compat_fail"] = "Requires v{0}+";
            cn["store_local_preview_note"] = "个人桌面预览完全在本机生成，不会上传任何桌面图标或配置信息。";
            tw["store_local_preview_note"] = "個人桌面預覽完全在本機產生，不會上傳任何桌面圖示或設定資訊。";
            en["store_local_preview_note"] = "Personal layout previews are rendered 100% locally; nothing is ever uploaded.";
            cn["store_detail_meta_line"] = "版本：v{0}  ·  大小：{1}  ·  动画负担：{2}  ·  来源：{3}";
            tw["store_detail_meta_line"] = "版本：v{0}  ·  大小：{1}  ·  動畫負擔：{2}  ·  來源：{3}";
            en["store_detail_meta_line"] = "Version: v{0} - Size: {1} - Animation load: {2} - Source: {3}";
            cn["store_detail_changes_lbl"] = "此主题将修改：";
            tw["store_detail_changes_lbl"] = "此主題將修改：";
            en["store_detail_changes_lbl"] = "Modifies:";
            cn["store_scope_color"] = "配色";
            tw["store_scope_color"] = "配色";
            en["store_scope_color"] = "Color";
            cn["store_scope_material"] = "玻璃材质";
            tw["store_scope_material"] = "玻璃材質";
            en["store_scope_material"] = "Material";
            cn["store_scope_border"] = "边框";
            tw["store_scope_border"] = "邊框";
            en["store_scope_border"] = "Border";
            cn["store_scope_decor"] = "装饰元素";
            tw["store_scope_decor"] = "裝飾元素";
            en["store_scope_decor"] = "Decor";
            cn["store_scope_animation"] = "动画效果";
            tw["store_scope_animation"] = "動畫效果";
            en["store_scope_animation"] = "Animation";
            cn["store_scope_audio"] = "主题音效";
            tw["store_scope_audio"] = "主題音效";
            en["store_scope_audio"] = "Audio";

            cn["store_btn_delete"] = "删除";
            tw["store_btn_delete"] = "刪除";
            en["store_btn_delete"] = "Delete";
            cn["store_btn_preview_layout"] = "用我的布局预览";
            tw["store_btn_preview_layout"] = "用我的版面預覽";
            en["store_btn_preview_layout"] = "Preview on My Layout";
            cn["store_btn_preview_short"] = "预览";
            tw["store_btn_preview_short"] = "預覽";
            en["store_btn_preview_short"] = "Preview";
            cn["store_btn_download"] = "下载主题";
            tw["store_btn_download"] = "下載主題";
            en["store_btn_download"] = "Download";
            cn["store_btn_cancel_dl"] = "取消下载";
            tw["store_btn_cancel_dl"] = "取消下載";
            en["store_btn_cancel_dl"] = "Cancel";
            cn["store_btn_apply"] = "应用";
            tw["store_btn_apply"] = "套用";
            en["store_btn_apply"] = "Apply";
            cn["store_btn_detail"] = "详情与预览";
            tw["store_btn_detail"] = "詳情與預覽";
            en["store_btn_detail"] = "Details & Preview";

            cn["store_status_cancelling"] = "正在取消下载…";
            tw["store_status_cancelling"] = "正在取消下載…";
            en["store_status_cancelling"] = "Cancelling download...";
            cn["store_status_downloading"] = "正在下载并校验官方主题包…";
            tw["store_status_downloading"] = "正在下載並校驗官方主題包…";
            en["store_status_downloading"] = "Downloading and verifying official theme pack...";
            cn["store_status_downloading_short"] = "下载中…";
            tw["store_status_downloading_short"] = "下載中…";
            en["store_status_downloading_short"] = "Downloading...";
            cn["store_status_dl_done"] = "下载校验完成！当前桌面未自动改动，点击「应用」即可启用。";
            tw["store_status_dl_done"] = "下載校驗完成！目前桌面未自動改動，點擊「套用」即可啟用。";
            en["store_status_dl_done"] = "Downloaded and verified! Click Apply whenever you want to enable it.";
            cn["store_status_dl_fail"] = "下载未完成：{0}";
            tw["store_status_dl_fail"] = "下載未完成：{0}";
            en["store_status_dl_fail"] = "Download failed: {0}";

            cn["store_downloaded_subhdr"] = "已下载的商店主题包（支持离线随时切换）";
            tw["store_downloaded_subhdr"] = "已下載的商店主題包（支援離線隨時切換）";
            en["store_downloaded_subhdr"] = "Downloaded Store Packs (Offline Ready)";
            cn["store_in_use_tag"] = "使用中";
            tw["store_in_use_tag"] = "使用中";
            en["store_in_use_tag"] = "Active";
            cn["store_filter_all"] = "全部主题";
            tw["store_filter_all"] = "全部主題";
            en["store_filter_all"] = "All";
            cn["store_filter_avail"] = "未下载";
            tw["store_filter_avail"] = "未下載";
            en["store_filter_avail"] = "Available";
            cn["store_filter_dl"] = "已下载";
            tw["store_filter_dl"] = "已下載";
            en["store_filter_dl"] = "Downloaded";
            cn["store_filter_empty"] = "当前筛选下暂无主题包。";
            tw["store_filter_empty"] = "目前篩選下暫無主題包。";
            en["store_filter_empty"] = "No theme packs match this filter.";
            cn["store_refresh_btn"] = "刷新商店";
            tw["store_refresh_btn"] = "重新整理商店";
            en["store_refresh_btn"] = "Refresh Store";
            cn["store_refreshing"] = "刷新中…";
            tw["store_refreshing"] = "重新整理中…";
            en["store_refreshing"] = "Refreshing...";

            // Group A data safety user-visible recovery notices
            cn["cfg_warn_title"] = "琉璃桌面 · 配置安全提示";
            tw["cfg_warn_title"] = "琉璃桌面 · 設定安全提示";
            en["cfg_warn_title"] = "GlassDesk Config Safety";
            cn["cfg_warn_recovered_bak"] = "检测到主配置文件受损，已自动隔离原文件并从备份 (.bak) 完整恢复。";
            tw["cfg_warn_recovered_bak"] = "偵測到主設定檔受損，已自動隔離原檔案並從備份 (.bak) 完整恢復。";
            en["cfg_warn_recovered_bak"] = "Corrupted config.json was quarantined and automatically recovered from backup (.bak).";
            cn["cfg_warn_corrupt_locked"] = "主配置文件受损且暂无可用备份，原文件已隔离为 {0}；为防覆盖，已暂停自动保存。";
            tw["cfg_warn_corrupt_locked"] = "主設定檔受損且暫無可用備份，原檔案已隔離為 {0}；為防覆蓋，已暫停自動儲存。";
            en["cfg_warn_corrupt_locked"] = "config.json was corrupted with no valid backup (quarantined as {0}); auto-save paused to prevent overwrite.";
            cn["cfg_warn_newer_schema"] = "检测到更高版本的配置文件，已备份原件并启用只读保护，避免旧版覆盖新字段。";
            tw["cfg_warn_newer_schema"] = "偵測到更高版本的設定檔，已備份原件並啟用唯讀保護，避免舊版覆蓋新欄位。";
            en["cfg_warn_newer_schema"] = "Detected a newer config schema; backed up original and enabled read-only protection.";

            // Group B updater hardening user-visible statuses
            cn["upd_status_untrusted_mirror"] = "已拦截不受信任的镜像元数据或下载地址（需直连 GitHub 验证版本或校验和）。";
            tw["upd_status_untrusted_mirror"] = "已攔截不受信任的鏡像中繼資料或下載網址（需直連 GitHub 驗證版本或校驗和）。";
            en["upd_status_untrusted_mirror"] = "Blocked untrusted mirror metadata or download URL (requires direct GitHub verification).";
            cn["upd_status_downgrade_blocked"] = "已拦截旧版本降级包，当前版本保持不变。";
            tw["upd_status_downgrade_blocked"] = "已攔截舊版本降級包，目前版本保持不變。";
            en["upd_status_downgrade_blocked"] = "Blocked downgrade package; current version kept safely.";
            cn["upd_status_version_mismatch"] = "安装包内部版本号与发布标签不一致，已拒绝安装。";
            tw["upd_status_version_mismatch"] = "安裝包內部版本號與發佈標籤不一致，已拒絕安裝。";
            en["upd_status_version_mismatch"] = "Downloaded executable version does not match release tag; install aborted.";
            cn["upd_status_timeout"] = "下载更新超时，已清理临时文件（30 分钟后自动重试，也可手动重试）。";
            tw["upd_status_timeout"] = "下載更新逾時，已清理暫存檔案（30 分鐘後自動重試，也可手動重試）。";
            en["upd_status_timeout"] = "Update download timed out and temp files were cleaned (will retry later or retry manually).";
            cn["upd_status_busy_other"] = "另一个更新任务正在进行中，请稍候。";
            tw["upd_status_busy_other"] = "另一個更新任務正在進行中，請稍候。";
            en["upd_status_busy_other"] = "Another update process is already running; please wait.";
            cn["upd_balloon_need_admin"] = "发现新版本 v{0}，因当前目录需要管理员权限，请打开设置页点击「立即检查更新」确认升级。";
            tw["upd_balloon_need_admin"] = "發現新版本 v{0}，因目前目錄需要管理員權限，請開啟設定頁點擊「立即檢查更新」確認升級。";
            en["upd_balloon_need_admin"] = "Version v{0} is available, but updating this folder requires admin permission. Click Check Now in Settings to proceed.";

            // Group C8 Easter egg accessibility controls
            cn["set_easter_enable_title"] = "开启英雄饰件全屏互动彩蛋";
            tw["set_easter_enable_title"] = "開啟英雄飾件全螢幕互動彩蛋";
            en["set_easter_enable_title"] = "Enable Hero Full-Screen Easter Eggs";
            cn["set_easter_enable_desc"] = "关闭后长按圣诞树/金龙/星空或点击苦力怕不再触发全屏演出（全屏游戏或演示时自动避让）";
            tw["set_easter_enable_desc"] = "關閉後長按聖誕樹/金龍/星空或點擊苦力怕不再觸發全螢幕演出（全螢幕遊戲或簡報時自動避讓）";
            en["set_easter_enable_desc"] = "When disabled, hero ornaments will not launch full-screen shows (always suppressed during fullscreen apps)";
            cn["set_easter_reduce_flash_title"] = "减弱彩蛋强闪光（光敏友好）";
            tw["set_easter_reduce_flash_title"] = "減弱彩蛋強閃光（光敏友善）";
            en["set_easter_reduce_flash_title"] = "Reduce Easter Egg Flash (Photosensitivity-Safe)";
            cn["set_easter_reduce_flash_desc"] = "限制日冕耀斑与爆闪峰值曝光，柔和苦力怕爆炸闪光，适合光敏或夜间环境";
            tw["set_easter_reduce_flash_desc"] = "限制日冕耀斑與爆閃峰值曝光，柔和苦力怕爆炸閃光，適合光敏或夜間環境";
            en["set_easter_reduce_flash_desc"] = "Caps peak flare/flash exposure and softens Creeper blast flash for photosensitivity comfort";

            // Group D & E: Redesigned 3-tab Settings (System / Appearance / Language), Danger Zone, 3-Step Wizard, Toasts
            cn["set_nav_sys"] = "系统";
            tw["set_nav_sys"] = "系統";
            en["set_nav_sys"] = "System";
            cn["set_nav_sys_sub"] = "启动、性能、显示、更新与数据恢复";
            tw["set_nav_sys_sub"] = "啟動、效能、顯示、更新與資料還原";
            en["set_nav_sys_sub"] = "Startup, performance, displays, updates & recovery";

            cn["set_nav_app"] = "外观";
            tw["set_nav_app"] = "外觀";
            en["set_nav_app"] = "Appearance";
            cn["set_nav_app_sub"] = "传送带与收纳箱布局、琉璃材质、主题与官方商店";
            tw["set_nav_app_sub"] = "傳送帶與收納箱版面、琉璃材質、主題與官方商店";
            en["set_nav_app_sub"] = "Widgets, glass materials, themes & official store";

            cn["set_nav_lang"] = "语言";
            tw["set_nav_lang"] = "語言";
            en["set_nav_lang"] = "Language";
            cn["set_nav_lang_sub"] = "界面语言与区域字体回退（切换即时生效）";
            tw["set_nav_lang_sub"] = "介面語言與區域字型回退（切換即時生效）";
            en["set_nav_lang_sub"] = "Interface language & regional typography (instant switch)";

            cn["set_subtab_widgets_style"] = "组件与样式";
            tw["set_subtab_widgets_style"] = "元件與樣式";
            en["set_subtab_widgets_style"] = "Widgets & Style";
            cn["set_subtab_themes_store"] = "主题与商店";
            tw["set_subtab_themes_store"] = "主題與商店";
            en["set_subtab_themes_store"] = "Themes & Store";

            cn["set_card_startup"] = "启动与后台";
            tw["set_card_startup"] = "啟動與背景";
            en["set_card_startup"] = "Startup & Background";
            cn["set_card_sound"] = "声音";
            tw["set_card_sound"] = "聲音";
            en["set_card_sound"] = "Sound";
            cn["set_card_update"] = "自动更新";
            tw["set_card_update"] = "自動更新";
            en["set_card_update"] = "Updates";
            cn["set_card_recovery"] = "恢复与向导";
            tw["set_card_recovery"] = "還原與精靈";
            en["set_card_recovery"] = "Recovery & Wizards";
            cn["set_card_danger"] = "危险区";
            tw["set_card_danger"] = "危險區";
            en["set_card_danger"] = "Danger Zone";
            cn["set_card_danger_sub"] = "以下操作会重置配置或卸载应用，不会删除文件收纳箱中的真实文件";
            tw["set_card_danger_sub"] = "以下操作會重設設定或解除安裝，不會刪除檔案收納箱中的真實檔案";
            en["set_card_danger_sub"] = "Resets preferences or uninstalls GlassDesk; real files in FileBox are never deleted";
            cn["set_card_about"] = "关于与支持";
            tw["set_card_about"] = "關於與支持";
            en["set_card_about"] = "About & Support";

            cn["set_card_dock_mgr"] = "传送带管理";
            tw["set_card_dock_mgr"] = "傳送帶管理";
            en["set_card_dock_mgr"] = "Conveyor Management";
            cn["set_card_dock_disp"] = "传送带 · 显示";
            tw["set_card_dock_disp"] = "傳送帶 · 顯示";
            en["set_card_dock_disp"] = "Conveyor · Display";
            cn["set_card_dock_motion"] = "传送带 · 运动";
            tw["set_card_dock_motion"] = "傳送帶 · 運動";
            en["set_card_dock_motion"] = "Conveyor · Motion";
            cn["set_card_box_disp"] = "文件收纳箱 · 显示";
            tw["set_card_box_disp"] = "檔案收納箱 · 顯示";
            en["set_card_box_disp"] = "FileBox · Display";
            cn["set_card_box_behavior"] = "文件收纳箱 · 行为";
            tw["set_card_box_behavior"] = "檔案收納箱 · 行為";
            en["set_card_box_behavior"] = "FileBox · Behavior";
            cn["set_card_lang_ui"] = "界面语言";
            tw["set_card_lang_ui"] = "介面語言";
            en["set_card_lang_ui"] = "Interface Language";
            cn["set_card_lang_info"] = "多语言说明";
            tw["set_card_lang_info"] = "多語言說明";
            en["set_card_lang_info"] = "Language Info";

            cn["set_apply_effect_hint"] = "应用后生效";
            tw["set_apply_effect_hint"] = "套用後生效";
            en["set_apply_effect_hint"] = "Takes effect on Apply";
            cn["set_dock_empty_hint"] = "当前没有传送带，点击右侧按钮新建一条。";
            tw["set_dock_empty_hint"] = "目前沒有傳送帶，點擊右側按鈕新增一條。";
            en["set_dock_empty_hint"] = "No conveyors yet. Create one to start organizing desktop apps.";
            cn["set_dock_del_last_tip"] = "至少保留 1 条传送带，无法删除最后一条";
            tw["set_dock_del_last_tip"] = "至少保留 1 條傳送帶，無法刪除最後一條";
            en["set_dock_del_last_tip"] = "At least one conveyor must remain";
            cn["set_dock_rename_short"] = "重命名";
            tw["set_dock_rename_short"] = "重新命名";
            en["set_dock_rename_short"] = "Rename";
            cn["set_dock_current_prefix"] = "当前对象：{0}";
            tw["set_dock_current_prefix"] = "目前物件：{0}";
            en["set_dock_current_prefix"] = "Selected: {0}";
            cn["set_box_open_err"] = "无法打开目录：{0}";
            tw["set_box_open_err"] = "無法開啟目錄：{0}";
            en["set_box_open_err"] = "Could not open folder: {0}";
            cn["set_box_null_hint"] = "文件收纳箱配置不可用。";
            tw["set_box_null_hint"] = "檔案收納箱設定不可用。";
            en["set_box_null_hint"] = "FileBox configuration is unavailable.";

            cn["set_row_reset_desc"] = "将外观、性能与开关恢复为出厂默认值（不删除收纳箱文件）";
            tw["set_row_reset_desc"] = "將外觀、效能與開關重設為出廠預設值（不刪除收納箱檔案）";
            en["set_row_reset_desc"] = "Restore default style, performance & toggles (keeps FileBox files)";
            cn["set_row_uninst_desc"] = "安全还原已收纳的桌面快捷方式与任务栏外观后移除程序";
            tw["set_row_uninst_desc"] = "安全還原已收納的桌面捷徑與工作列外觀後移除程式";
            en["set_row_uninst_desc"] = "Restores desktop shortcuts & taskbar appearance before removing GlassDesk";

            cn["set_row_setup_wiz_desc"] = "重新打开引导向导，调整风格、桌面收纳与任务栏联动";
            tw["set_row_setup_wiz_desc"] = "重新開啟引導精靈，調整風格、桌面收納與工作列聯動";
            en["set_row_setup_wiz_desc"] = "Re-open setup wizard for style, desktop collection & taskbar sync";
            cn["set_row_import_wiz_desc"] = "从桌面选择需要导入到传送带的快捷方式";
            tw["set_row_import_wiz_desc"] = "從桌面選擇需要匯入至傳送帶的捷徑";
            en["set_row_import_wiz_desc"] = "Select desktop shortcuts to import into your conveyor";
            cn["set_row_restore_all_desc"] = "将所有已收纳的快捷方式原位放回桌面，保留原文件名";
            tw["set_row_restore_all_desc"] = "將所有已收納的捷徑原位放回桌面，保留原檔名";
            en["set_row_restore_all_desc"] = "Restore all collected shortcuts back to your desktop";
            cn["set_row_rec_mgr_desc"] = "查看每条快捷方式的备份来源、还原状态并单项重试";
            tw["set_row_rec_mgr_desc"] = "檢視每條捷徑的備份來源、還原狀態並單項重試";
            en["set_row_rec_mgr_desc"] = "Inspect managed shortcut provenance, restore status & retry";
            cn["set_row_pin_layout_desc"] = "锁定当前桌面图标坐标快照，以便日后精准恢复";
            tw["set_row_pin_layout_desc"] = "鎖定目前桌面圖示座標快照，以便日後精準還原";
            en["set_row_pin_layout_desc"] = "Pin current desktop icon coordinates for exact recovery";

            cn["set_lang_complete_badge"] = "完整支持";
            tw["set_lang_complete_badge"] = "完整支援";
            en["set_lang_complete_badge"] = "Complete";
            cn["set_lang_community_badge"] = "社区翻译 · {0}%";
            tw["set_lang_community_badge"] = "社群翻譯 · {0}%";
            en["set_lang_community_badge"] = "Community · {0}%";
            cn["set_lang_instant_hint"] = "3 种完整支持（简体中文 / 繁體中文 / English）+ 9 种社区语言（未翻译条目自动回退英文）。切换后界面即时生效，点击底部「应用」即可永久保存。";
            tw["set_lang_instant_hint"] = "3 種完整支援（簡體中文 / 繁體中文 / English）+ 9 種社群語言（未翻譯條目自動回退英文）。切換後介面即時生效，點擊底部「套用」即可永久儲存。";
            en["set_lang_instant_hint"] = "3 complete languages (zh-CN / zh-TW / en) + 9 community translations (untranslated items fall back to English). Switching previews immediately; click Apply to persist.";
            cn["set_lang_contribute_btn"] = "参与社区翻译 (GitHub)";
            tw["set_lang_contribute_btn"] = "參與社群翻譯 (GitHub)";
            en["set_lang_contribute_btn"] = "Contribute Translations (GitHub)";

            cn["set_files_count.one"] = "{0} 个文件";
            tw["set_files_count.one"] = "{0} 個檔案";
            en["set_files_count.one"] = "{0} file";
            cn["set_files_count.other"] = "{0} 个文件";
            tw["set_files_count.other"] = "{0} 個檔案";
            en["set_files_count.other"] = "{0} files";

            // Group E3/E4: Misclick guard, Undo toast, Multi-monitor recovery toast, 3-Step First-Run Wizard
            cn["creeper_confirm_toast"] = "再点一次引爆苦力怕彩蛋（桌面图标将弹跳约 5 秒，按 Esc 随时还原）";
            tw["creeper_confirm_toast"] = "再點一次引爆苦力怕彩蛋（桌面圖示將彈跳約 5 秒，按 Esc 隨時還原）";
            en["creeper_confirm_toast"] = "Click again to detonate Creeper Easter egg (~5s desktop bounce, Esc to restore)";
            cn["undo_toast_removed"] = "已移出「{0}」";
            tw["undo_toast_removed"] = "已移出「{0}」";
            en["undo_toast_removed"] = "Removed \"{0}\"";
            cn["undo_toast_btn"] = "撤销";
            tw["undo_toast_btn"] = "復原";
            en["undo_toast_btn"] = "Undo";
            cn["disp_recovered_toast"] = "显示器配置已变更，已将离开屏幕的组件按比例移回主屏";
            tw["disp_recovered_toast"] = "顯示器設定已變更，已將離開螢幕的元件按比例移回主螢幕";
            en["disp_recovered_toast"] = "Display layout changed; off-screen widgets were moved proportionally to the primary monitor";

            cn["wiz3_title"] = "欢迎使用琉璃桌面 GlassDesk";
            tw["wiz3_title"] = "歡迎使用琉璃桌面 GlassDesk";
            en["wiz3_title"] = "Welcome to GlassDesk";
            cn["wiz3_step1_title"] = "1. 选择桌面风格";
            tw["wiz3_step1_title"] = "1. 選擇桌面風格";
            en["wiz3_step1_title"] = "1. Choose Your Style";
            cn["wiz3_step1_desc"] = "挑选一套喜欢的毛玻璃质感，之后随时可在设置中心自由切换与微调。";
            tw["wiz3_step1_desc"] = "挑選一套喜歡的毛玻璃質感，之後隨時可在設定中心自由切換與微調。";
            en["wiz3_step1_desc"] = "Pick a glass look to start with — you can customize everything later in Settings.";
            cn["wiz3_style_liquid_title"] = "极简液态";
            tw["wiz3_style_liquid_title"] = "極簡液態";
            en["wiz3_style_liquid_title"] = "Minimal Liquid";
            cn["wiz3_style_liquid_desc"] = "通透高光液态玻璃，清爽不遮挡壁纸";
            tw["wiz3_style_liquid_desc"] = "通透高光液態玻璃，清爽不遮擋桌布";
            en["wiz3_style_liquid_desc"] = "Crisp translucent liquid glass that lets your wallpaper shine";
            cn["wiz3_style_frosted_title"] = "柔光磨砂";
            tw["wiz3_style_frosted_title"] = "柔光磨砂";
            en["wiz3_style_frosted_title"] = "Soft Frosted";
            cn["wiz3_style_frosted_desc"] = "柔和磨砂亚克力，深浅壁纸下均有高对比度";
            tw["wiz3_style_frosted_desc"] = "柔和磨砂壓克力，深淺桌布下均有高對比度";
            en["wiz3_style_frosted_desc"] = "Balanced frosted acrylic with reliable legibility on any wallpaper";
            cn["wiz3_style_starry_title"] = "星辰昼夜";
            tw["wiz3_style_starry_title"] = "星辰晝夜";
            en["wiz3_style_starry_title"] = "Starry Day & Night";
            cn["wiz3_style_starry_desc"] = "白天金色日冕、夜晚紫晶银河，随昼夜自动流转";
            tw["wiz3_style_starry_desc"] = "白天金色日冕、夜晚紫晶銀河，隨晝夜自動流轉";
            en["wiz3_style_starry_desc"] = "Golden solar corona by day and amethyst galaxy by night";

            cn["wiz3_step2_title"] = "2. 桌面快捷方式收纳";
            tw["wiz3_step2_title"] = "2. 桌面捷徑收納";
            en["wiz3_step2_title"] = "2. Desktop Shortcuts";
            cn["wiz3_step2_desc"] = "选择是否将桌面快捷方式导入传送带。所有收纳记录均受原子备份保护，随时可一键原位还原，绝不删除真实文件。";
            tw["wiz3_step2_desc"] = "選擇是否將桌面捷徑匯入傳送帶。所有收納紀錄均受原子備份保護，隨時可一鍵原位還原，絕不刪除真實檔案。";
            en["wiz3_step2_desc"] = "Choose how to import desktop shortcuts. Every managed shortcut can be restored to its exact original spot in 1 click.";
            cn["wiz3_step2_assurance"] = "安全承诺：仅处理勾选的快捷方式，随时可在托盘「恢复桌面」一键原位还原。";
            tw["wiz3_step2_assurance"] = "安全承諾：僅處理勾選的捷徑，隨時可在工作列「還原桌面」一鍵原位還原。";
            en["wiz3_step2_assurance"] = "Safety promise: only selected shortcuts are touched, with 1-click lossless restore anytime from the tray.";

            cn["wiz3_step3_title"] = "3. 任务栏联动与启动方式";
            tw["wiz3_step3_title"] = "3. 工作列聯動與啟動方式";
            en["wiz3_step3_title"] = "3. Taskbar Sync & Startup";
            cn["wiz3_step3_desc"] = "决定是否将系统任务栏与琉璃桌面配色联动（默认关闭），以及运行方式。";
            tw["wiz3_step3_desc"] = "決定是否將系統工作列與琉璃桌面配色聯動（預設關閉），以及執行方式。";
            en["wiz3_step3_desc"] = "Decide whether to sync Windows taskbar styling (off by default) and choose portable or installed mode.";
            cn["wiz3_tb_title"] = "开启任务栏外观联动（默认关闭）";
            tw["wiz3_tb_title"] = "開啟工作列外觀聯動（預設關閉）";
            en["wiz3_tb_title"] = "Enable Taskbar Appearance Sync (Off by default)";
            cn["wiz3_tb_desc"] = "开启后会修改 Windows 系统强调色以匹配琉璃材质，程序退出或卸载时会自动还原为原系统配色。";
            tw["wiz3_tb_desc"] = "開啟後會修改 Windows 系統強調色以匹配琉璃材質，程式退出或解除安裝時會自動還原為原系統配色。";
            en["wiz3_tb_desc"] = "Modifies Windows Accent color to match glass tint; automatically restored to your original palette on exit or uninstall.";
            cn["wiz3_skip_btn"] = "跳过此步";
            tw["wiz3_skip_btn"] = "略過此步";
            en["wiz3_skip_btn"] = "Skip";
            cn["wiz3_finish_btn"] = "开始使用琉璃桌面";
            tw["wiz3_finish_btn"] = "開始使用琉璃桌面";
            en["wiz3_finish_btn"] = "Start Using GlassDesk";
            cn["wiz3_full_opts_link"] = "需要自定义安装目录、性能档位或逐项勾选？打开完整 7 步高级向导";
            tw["wiz3_full_opts_link"] = "需要自訂安裝目錄、效能檔位或逐項勾選？開啟完整 7 步進階精靈";
            en["wiz3_full_opts_link"] = "Need custom install directory, performance tier, or per-item selection? Open full 7-step setup";
        }

        private static void PutV15(
            Dictionary<string, string> dict,
            string gripTip, string gripTipLocked,
            string popupEmpty, string popupIconTip,
            string trayCheckUpdate,
            string perfCardTitle, string perfFpsLabel, string perfFpsUnlimited, string perfFpsUnlimitedLong, string perfFpsDesc,
            string perfSmoothTitle, string perfSmoothDesc,
            string updCardTitle, string updAutoTitle, string updAutoDesc,
            string updIntervalLabel, string updInt24, string updInt48, string updInt168,
            string updMirrorTitle, string updMirrorDesc,
            string updBtnCheck, string updBtnChecking, string updMetaLine, string updNeverChecked,
            string updBalloonTitle, string updBalloonSuccess, string updBalloonRollback,
            string updStatusChecking, string updStatusLatest, string updStatusAvailable,
            string updStatusDownloading, string updStatusApplying,
            string updStatusNetErr, string updStatusDlErr, string updStatusHashErr,
            string updStatusVerifyErr, string updStatusNeedAdmin, string updStatusFailed)
        {
            dict["dock_grip_tip"] = gripTip;
            dict["dock_grip_tip_locked"] = gripTipLocked;
            dict["popup_empty"] = popupEmpty;
            dict["popup_icon_tip"] = popupIconTip;
            dict["tray_check_update"] = trayCheckUpdate;
            dict["perf_card_title"] = perfCardTitle;
            dict["perf_fps_label"] = perfFpsLabel;
            dict["perf_fps_unlimited"] = perfFpsUnlimited;
            dict["perf_fps_unlimited_long"] = perfFpsUnlimitedLong;
            dict["perf_fps_desc"] = perfFpsDesc;
            dict["perf_smooth_title"] = perfSmoothTitle;
            dict["perf_smooth_desc"] = perfSmoothDesc;
            dict["upd_card_title"] = updCardTitle;
            dict["upd_auto_title"] = updAutoTitle;
            dict["upd_auto_desc"] = updAutoDesc;
            dict["upd_interval_label"] = updIntervalLabel;
            dict["upd_int_24"] = updInt24;
            dict["upd_int_48"] = updInt48;
            dict["upd_int_168"] = updInt168;
            dict["upd_mirror_title"] = updMirrorTitle;
            dict["upd_mirror_desc"] = updMirrorDesc;
            dict["upd_btn_check"] = updBtnCheck;
            dict["upd_btn_checking"] = updBtnChecking;
            dict["upd_meta_line"] = updMetaLine;
            dict["upd_never_checked"] = updNeverChecked;
            dict["upd_balloon_title"] = updBalloonTitle;
            dict["upd_balloon_success"] = updBalloonSuccess;
            dict["upd_balloon_rollback"] = updBalloonRollback;
            dict["upd_status_checking"] = updStatusChecking;
            dict["upd_status_latest"] = updStatusLatest;
            dict["upd_status_available"] = updStatusAvailable;
            dict["upd_status_downloading"] = updStatusDownloading;
            dict["upd_status_applying"] = updStatusApplying;
            dict["upd_status_net_err"] = updStatusNetErr;
            dict["upd_status_dl_err"] = updStatusDlErr;
            dict["upd_status_hash_err"] = updStatusHashErr;
            dict["upd_status_verify_err"] = updStatusVerifyErr;
            dict["upd_status_need_admin"] = updStatusNeedAdmin;
            dict["upd_status_failed"] = updStatusFailed;
        }

        private static void ApplyV15Strings(Dictionary<string, Dictionary<string, string>> all)
        {
            PutV15(all["zh-CN"],
                "单击展开/收起全部图标 · 按住拖动可移动位置",
                "单击展开/收起全部图标（多行网格视图）",
                "当前传送带还没有图标，可将快捷方式拖到这里",
                "{0}\n单击打开并收起 · 按住拖拽排序 · 右键管理",
                "检查更新...",
                "性能与帧率设置（消除卡顿 · 核显优化）",
                "帧率上限（30 ~ 无上限）",
                "无上限",
                "无上限（跟随屏幕最高刷新率）",
                "所有动画均按真实时间步长驱动，切换帧率不会改变滚动速度；静止或抽屉收起时自动休眠渲染循环。",
                "流畅模式（低功耗 / 核显推荐）",
                "关闭分层窗口实时 DWM 模糊与动态水波切片，保留半透明磨砂渐变与高对比文字，大幅降低 GPU 占用",
                "自动更新（GitHub Releases · 完整继承原样式）",
                "开启定时自动检查并静默更新",
                "发现新版本并校验通过后自动替换重启，config.json 与所有自定义样式 100% 保留（保留旧版 .bak 自动回滚）",
                "检查更新频率",
                "每 24 小时", "每 48 小时", "每周一次",
                "网络加速镜像兜底",
                "直连 GitHub 官方源失败时自动尝试加速镜像，并进行 PE 架构与 SHA-256 完整性校验",
                "🔄 立即检查更新", "正在检查更新...",
                "当前版本：v{0}  ·  上次检查：{1}", "尚未检查",
                "琉璃桌面 · 自动更新",
                "已自动更新到 v{0}，原有样式与全部配置已完整继承！",
                "新版本替换失败，已自动回滚至原版本并保持全部配置不变。",
                "正在连接 GitHub 检查最新版本...",
                "当前已是最新版本 (v{0})",
                "发现新版本 v{0}（自动更新已关闭，可手动点击更新）",
                "发现新版本 v{0}，正在后台下载并校验...",
                "校验通过，正在无缝更新至 v{0} 并重启...",
                "无法连接到更新服务器，请稍后重试。",
                "更新包下载失败，请检查网络后重试。",
                "更新包 SHA-256 校验未通过，已出于安全取消更新。",
                "更新文件完整性校验失败，已取消替换。",
                "发现新版本 v{0}，当前目录需要管理员权限，请点击「立即检查更新」手动授权。",
                "检查更新出错：{0}");

            PutV15(all["zh-TW"],
                "單擊展開/收合全部圖示 · 按住拖曳可移動位置",
                "單擊展開/收合全部圖示（多行網格檢視）",
                "目前傳送帶尚無圖示，可將捷徑拖曳至此",
                "{0}\n單擊開啟並收合 · 按住拖曳排序 · 右鍵管理",
                "檢查更新...",
                "效能與幀率設定（消除卡頓 · 內顯最佳化）",
                "幀率上限（30 ~ 無上限）",
                "無上限",
                "無上限（跟隨螢幕最高更新率）",
                "所有動畫皆依真實時間步長驅動，切換幀率不影響捲動速度；靜止或抽屜收合時自動休眠渲染迴圈。",
                "流暢模式（低功耗 / 內顯推薦）",
                "關閉即時 DWM 模糊與動態水波切片，保留磨砂漸層與高對比文字，大幅降低 GPU 負擔",
                "自動更新（GitHub Releases · 完整繼承原樣式）",
                "開啟定時自動檢查並靜默更新",
                "發現新版並驗證通過後自動替換重啟，完整保留 config.json 與所有自訂樣式（保留 .bak 失敗自動還原）",
                "檢查更新頻率",
                "每 24 小時", "每 48 小時", "每週一次",
                "網路加速鏡像備援",
                "直連 GitHub 失敗時自動嘗試加速鏡像，並進行 PE 架構與 SHA-256 完整性驗證",
                "🔄 立即檢查更新", "正在檢查更新...",
                "目前版本：v{0}  ·  上次檢查：{1}", "尚未檢查",
                "琉璃桌面 · 自動更新",
                "已自動更新至 v{0}，原有樣式與全部設定已完整繼承！",
                "新版替換失敗，已自動還原至原版本。",
                "正在連線 GitHub 檢查最新版本...",
                "目前已是最新版本 (v{0})",
                "發現新版本 v{0}（自動更新已關閉，可手動點擊更新）",
                "發現新版本 v{0}，正在背景下載並驗證...",
                "驗證通過，正在無縫更新至 v{0} 並重啟...",
                "無法連線至更新伺服器，請稍後重試。",
                "更新檔下載失敗，請檢查網路後重試。",
                "更新檔 SHA-256 驗證失敗，已取消更新。",
                "更新檔案完整性驗證失敗，已取消替換。",
                "發現新版本 v{0}，目前資料夾需要系統管理員權限，請手動點擊檢查更新。",
                "檢查更新發生錯誤：{0}");

            PutV15(all["en"],
                "Click to view all icons · Drag to move conveyor",
                "Click to expand/collapse all icons grid",
                "No icons yet — drop shortcuts or apps here",
                "{0}\nClick to launch & close · Drag to reorder · Right-click for menu",
                "Check for Updates...",
                "Performance & Frame Rate (Low-Latency / iGPU)",
                "Frame Rate Limit (30 ~ Unlimited)",
                "Unlimited",
                "Unlimited (Monitor Max Refresh)",
                "All motion uses real delta-time (dt), so scroll speed stays identical at every FPS. Rendering sleeps automatically when idle.",
                "Smooth Mode (Low Power / iGPU)",
                "Disables live DWM blur-behind and animated water ripple slices while keeping crisp glass gradients & readable text",
                "Auto-Update (GitHub Releases · Preserves Style)",
                "Automatically check & install updates silently",
                "Downloads verified releases, swaps GlassDesk.exe, keeps config.json & all custom styles 100% intact (with .bak rollback)",
                "Check Interval",
                "Every 24h", "Every 48h", "Weekly",
                "Mirror Fallback on Network Failure",
                "Tries official GitHub first; automatically falls back to acceleration mirrors with PE & SHA-256 verification",
                "🔄 Check for Updates Now", "Checking...",
                "Current: v{0}  ·  Last check: {1}", "Never",
                "GlassDesk · Auto-Update",
                "Updated to v{0}! All existing themes and settings were preserved.",
                "Update failed and was safely rolled back to the previous version.",
                "Checking GitHub Releases for updates...",
                "You are up to date (v{0})",
                "Update v{0} available (auto-update is off)",
                "Found v{0} — downloading & verifying...",
                "Verified! Updating to v{0} and restarting...",
                "Could not reach update server. Try again later.",
                "Download failed. Check your network and retry.",
                "SHA-256 checksum mismatch — update cancelled for safety.",
                "Downloaded executable failed integrity check.",
                "v{0} is ready, but this folder requires Administrator permission. Click Check Now to elevate.",
                "Update check failed: {0}");

            PutV15(all["ja"],
                "クリックで全アイコン表示 · ドラッグで位置移動",
                "クリックで全アイコングリッドを開閉",
                "アイコンがありません — ショートカットをここにドロップ",
                "{0}\nクリックで起動して閉じる · ドラッグで並替 · 右クリックで管理",
                "アップデートを確認...",
                "パフォーマンスとフレームレート",
                "フレームレート上限（30 ~ 無制限）",
                "無制限",
                "無制限（モニター最大リフレッシュ）",
                "すべてのアニメーションは実時間(dt)駆動のため速度は一定です。待機時は描画ループが自動休止します。",
                "スムーズモード（省電力 / 内蔵GPU向け）",
                "リアルタイムDWMぼかしと水波アニメーションを無効化し、透明グラデーションと鮮明な文字を維持します",
                "自動アップデート（GitHub Releases · 設定引継ぎ）",
                "定期チェックと自動サイレント更新を有効化",
                "検証済み最新版を自動適用し、config.json とスタイルを100%保持します（.bak自動ロールバック対応）",
                "確認間隔",
                "24時間ごと", "48時間ごと", "毎週",
                "ミラーフォールバック",
                "GitHub直結に失敗した場合のみミラーを自動試行（PE・SHA-256検証付き）",
                "🔄 今すぐ確認", "確認中...",
                "現在: v{0}  ·  最終確認: {1}", "未確認",
                "GlassDesk · 自動更新",
                "v{0} に更新しました！既存の設定とスタイルをすべて引き継ぎました。",
                "更新に失敗したため以前のバージョンへ自動復元しました。",
                "GitHub で最新バージョンを確認中...",
                "最新バージョンです (v{0})",
                "新バージョン v{0} があります（自動更新オフ）",
                "v{0} をダウンロード・検証中...",
                "検証完了、v{0} に更新して再起動します...",
                "更新サーバーに接続できませんでした。",
                "ダウンロードに失敗しました。",
                "SHA-256 検証に失敗したため中止しました。",
                "ファイル整合性チェックに失敗しました。",
                "v{0} の適用には管理者権限が必要です。「今すぐ確認」から実行してください。",
                "更新確認エラー: {0}");

            PutV15(all["ko"],
                "클릭하여 모든 아이콘 보기 · 드래그하여 위치 이동",
                "클릭하여 전체 아이콘 그리드 열기/닫기",
                "아이콘이 없습니다 — 바로 가기를 여기에 끌어다 놓으세요",
                "{0}\n클릭하여 실행 및 닫기 · 드래그 정렬 · 우클릭 메뉴",
                "업데이트 확인...",
                "성능 및 프레임 속도 설정",
                "프레임 속도 제한 (30 ~ 무제한)",
                "무제한",
                "무제한 (모니터 최대 주사율)",
                "모든 애니메이션은 실제 시간(dt) 기준으로 동작해 FPS가 바뀌어도 속도가 동일합니다. 유휴 시 자동 절전됩니다.",
                "부드러움 모드 (저전력 / 내장 그래픽)",
                "실시간 DWM 블러와 물결 슬라이스를 꺼서 GPU 부하를 크게 줄이고 유리 그라데이션과 선명한 글자를 유지합니다",
                "자동 업데이트 (GitHub Releases · 스타일 유지)",
                "주기적 자동 확인 및 백그라운드 업데이트",
                "검증된 새 버전을 자동 교체·재시작하며 config.json 및 모든 스타일을 100% 유지합니다 (.bak 자동 롤백)",
                "확인 주기",
                "24시간마다", "48시간마다", "매주",
                "미러 서버 자동 대체",
                "GitHub 직접 연결 실패 시 미러를 자동 시도하며 PE 및 SHA-256 무결성 검증을 수행합니다",
                "🔄 지금 업데이트 확인", "확인 중...",
                "현재 버전: v{0}  ·  마지막 확인: {1}", "없음",
                "GlassDesk · 자동 업데이트",
                "v{0}(으)로 업데이트되었습니다! 기존 테마와 설정이 모두 유지되었습니다.",
                "업데이트에 실패하여 이전 버전으로 자동 복구되었습니다.",
                "GitHub에서 최신 버전을 확인하는 중...",
                "최신 버전입니다 (v{0})",
                "새 버전 v{0} 사용 가능 (자동 업데이트 꺼짐)",
                "v{0} 다운로드 및 검증 중...",
                "검증 완료! v{0}(으)로 업데이트 후 재시작합니다...",
                "업데이트 서버에 연결할 수 없습니다.",
                "다운로드에 실패했습니다.",
                "SHA-256 해시 불일치로 업데이트를 취소했습니다.",
                "실행 파일 무결성 검증에 실패했습니다.",
                "v{0} 업데이트에 관리자 권한이 필요합니다. 지금 확인을 눌러 진행하세요.",
                "업데이트 확인 오류: {0}");

            PutV15(all["es"],
                "Clic: ver todos los iconos · Arrastrar: mover barra",
                "Clic para mostrar/ocultar todos los iconos",
                "Sin iconos — arrastra accesos directos aquí",
                "{0}\nClic: abrir y cerrar · Arrastrar: ordenar · Clic derecho: menú",
                "Buscar actualizaciones...",
                "Rendimiento y FPS",
                "Límite de FPS (30 ~ Sin límite)",
                "Sin límite",
                "Sin límite (máx. del monitor)",
                "Todas las animaciones usan tiempo real (dt). El bucle de renderizado se suspende en reposo.",
                "Modo fluido (bajo consumo / iGPU)",
                "Desactiva el desenfoque DWM en vivo y las ondas de agua para máxima fluidez",
                "Actualización automática (GitHub Releases)",
                "Buscar e instalar actualizaciones automáticamente",
                "Mantiene config.json y todos tus estilos intactos (con respaldo .bak)",
                "Frecuencia",
                "Cada 24h", "Cada 48h", "Semanal",
                "Usar espejo si falla GitHub",
                "Intenta GitHub oficial primero y usa espejos solo si falla, con verificación PE/SHA-256",
                "🔄 Buscar ahora", "Buscando...",
                "Actual: v{0}  ·  Última vez: {1}", "Nunca",
                "GlassDesk · Actualización",
                "¡Actualizado a v{0}! Se conservaron todos tus estilos y ajustes.",
                "La actualización falló y se restauró la versión anterior.",
                "Buscando nueva versión en GitHub...",
                "Ya tienes la última versión (v{0})",
                "Versión v{0} disponible (auto-actualización desactivada)",
                "Descargando y verificando v{0}...",
                "Verificado. Actualizando a v{0} y reiniciando...",
                "No se pudo conectar al servidor.",
                "Error al descargar la actualización.",
                "Error de SHA-256: actualización cancelada.",
                "Error de integridad del ejecutable.",
                "v{0} requiere permisos de administrador. Pulsa Buscar ahora.",
                "Error al comprobar: {0}");

            PutV15(all["fr"],
                "Clic : tous les icônes · Glisser : déplacer",
                "Clic pour afficher/masquer tous les icônes",
                "Aucun icône — déposez des raccourcis ici",
                "{0}\nClic : ouvrir · Glisser : réorganiser · Clic droit : menu",
                "Vérifier les mises à jour...",
                "Performances et FPS",
                "Limite de FPS (30 ~ Illimité)",
                "Illimité",
                "Illimité (fréquence max écran)",
                "Animations basées sur le temps réel (dt). Mise en veille automatique au repos.",
                "Mode fluide (basse conso / iGPU)",
                "Désactive le flou DWM temps réel et les reflets animés pour réduire la charge GPU",
                "Mise à jour automatique (GitHub Releases)",
                "Vérifier et installer automatiquement",
                "Préserve 100% de config.json et de vos styles (avec retour arrière .bak)",
                "Fréquence",
                "Toutes les 24h", "Toutes les 48h", "Hebdomadaire",
                "Miroir de secours",
                "GitHub officiel en priorité, miroir en secours avec vérification PE et SHA-256",
                "🔄 Vérifier maintenant", "Vérification...",
                "Actuelle : v{0}  ·  Dernière vérif. : {1}", "Jamais",
                "GlassDesk · Mise à jour",
                "Mis à jour vers v{0} ! Vos thèmes et réglages sont conservés.",
                "Échec de mise à jour, version précédente restaurée.",
                "Recherche de mise à jour sur GitHub...",
                "Vous êtes à jour (v{0})",
                "Version v{0} disponible (mise à jour auto désactivée)",
                "Téléchargement et vérification de v{0}...",
                "Vérifié ! Mise à jour vers v{0} et redémarrage...",
                "Impossible de joindre le serveur.",
                "Échec du téléchargement.",
                "Erreur SHA-256 : mise à jour annulée.",
                "Échec de vérification d'intégrité.",
                "v{0} nécessite des droits administrateur.",
                "Erreur : {0}");

            PutV15(all["de"],
                "Klick: alle Symbole · Ziehen: Leiste bewegen",
                "Klick zum Öffnen/Schließen aller Symbole",
                "Keine Symbole — Verknüpfungen hierher ziehen",
                "{0}\nKlick: starten · Ziehen: sortieren · Rechtsklick: Menü",
                "Nach Updates suchen...",
                "Leistung & Bildrate (FPS)",
                "FPS-Limit (30 ~ Unbegrenzt)",
                "Unbegrenzt",
                "Unbegrenzt (Monitor-Max)",
                "Alle Animationen nutzen echte Zeit (dt). Im Leerlauf pausiert die Render-Schleife automatisch.",
                "Flüssig-Modus (Energiesparen / iGPU)",
                "Deaktiviert Live-DWM-Unschärfe & Wasserwellen für maximale Geschwindigkeit",
                "Auto-Update (GitHub Releases)",
                "Automatisch prüfen und still aktualisieren",
                "Behält config.json und alle Designs vollständig bei (mit .bak-Rollback)",
                "Prüfintervall",
                "Alle 24h", "Alle 48h", "Wöchentlich",
                "Mirror-Fallback bei Netzwerkfehler",
                "Nutzt zuerst GitHub, sonst Spiegelserver mit PE- & SHA-256-Prüfung",
                "🔄 Jetzt prüfen", "Prüfe...",
                "Aktuell: v{0}  ·  Zuletzt geprüft: {1}", "Nie",
                "GlassDesk · Auto-Update",
                "Auf v{0} aktualisiert! Alle Designs und Einstellungen wurden übernommen.",
                "Update fehlgeschlagen — vorherige Version wiederhergestellt.",
                "Suche auf GitHub nach Updates...",
                "Aktuellste Version installiert (v{0})",
                "Version v{0} verfügbar (Auto-Update aus)",
                "Lade & prüfe v{0}...",
                "Geprüft! Aktualisiere auf v{0} und starte neu...",
                "Update-Server nicht erreichbar.",
                "Download fehlgeschlagen.",
                "SHA-256 stimmt nicht überein — abgebrochen.",
                "Integritätsprüfung fehlgeschlagen.",
                "v{0} benötigt Administratorrechte.",
                "Update-Fehler: {0}");

            PutV15(all["ru"],
                "Клик: все значки · Перетаскивание: переместить",
                "Нажмите, чтобы показать/скрыть все значки",
                "Нет значков — перетащите ярлыки сюда",
                "{0}\nКлик: открыть · Перетаскивание: порядок · ПКМ: меню",
                "Проверить обновления...",
                "Производительность и FPS",
                "Лимит FPS (30 ~ Без лимита)",
                "Без лимита",
                "Без лимита (макс. монитора)",
                "Анимация зависит от реального времени (dt). В простое цикл рендера засыпает.",
                "Плавный режим (iGPU / экономия)",
                "Отключает DWM-размытие и анимацию волн, сохраняя стиль и чёткий текст",
                "Автообновление (GitHub Releases)",
                "Проверять и обновлять автоматически",
                "Сохраняет config.json и все ваши стили на 100% (резервная копия .bak)",
                "Интервал проверки",
                "Каждые 24ч", "Каждые 48ч", "Еженедельно",
                "Резервные зеркала",
                "Сначала GitHub, при ошибке — зеркала с проверкой PE и SHA-256",
                "🔄 Проверить сейчас", "Проверка...",
                "Версия: v{0}  ·  Проверка: {1}", "Никогда",
                "GlassDesk · Обновление",
                "Обновлено до v{0}! Все темы и настройки сохранены.",
                "Ошибка обновления — выполнен откат к прошлой версии.",
                "Проверка обновлений на GitHub...",
                "У вас последняя версия (v{0})",
                "Доступна v{0} (автообновление выкл.)",
                "Загрузка и проверка v{0}...",
                "Проверено! Обновление до v{0} и перезапуск...",
                "Не удалось подключиться к серверу.",
                "Ошибка загрузки.",
                "Ошибка SHA-256 — обновление отменено.",
                "Ошибка целостности файла.",
                "Для v{0} нужны права администратора.",
                "Ошибка: {0}");

            PutV15(all["pt"],
                "Clique: ver todos os ícones · Arraste: mover",
                "Clique para abrir/fechar todos os ícones",
                "Sem ícones — arraste atalhos para cá",
                "{0}\nClique: abrir · Arraste: ordenar · Botão direito: menu",
                "Verificar atualizações...",
                "Desempenho e FPS",
                "Limite de FPS (30 ~ Ilimitado)",
                "Ilimitado",
                "Ilimitado (máx. do monitor)",
                "Animações usam tempo real (dt). O renderizador entra em repouso quando inativo.",
                "Modo fluido (baixo consumo / iGPU)",
                "Desativa desfoque DWM ao vivo e ondas de água para maior fluidez",
                "Atualização automática (GitHub Releases)",
                "Verificar e atualizar silenciosamente",
                "Preserva config.json e todos os estilos (com rollback .bak)",
                "Intervalo",
                "A cada 24h", "A cada 48h", "Semanal",
                "Espelho alternativo",
                "Tenta o GitHub oficial primeiro; usa espelhos só em falha, com validação PE/SHA-256",
                "🔄 Verificar agora", "Verificando...",
                "Atual: v{0}  ·  Última verif.: {1}", "Nunca",
                "GlassDesk · Atualização",
                "Atualizado para v{0}! Todos os estilos e ajustes foram mantidos.",
                "Falha ao atualizar — versão anterior restaurada.",
                "Verificando atualizações no GitHub...",
                "Você já está na versão mais recente (v{0})",
                "Versão v{0} disponível (auto-atualização desligada)",
                "Baixando e verificando v{0}...",
                "Verificado! Atualizando para v{0} e reiniciando...",
                "Não foi possível conectar ao servidor.",
                "Falha no download.",
                "Erro SHA-256 — atualização cancelada.",
                "Falha na verificação de integridade.",
                "v{0} requer permissão de administrador.",
                "Erro: {0}");

            PutV15(all["it"],
                "Clic: tutte le icone · Trascina: sposta barra",
                "Clic per aprire/chiudere tutte le icone",
                "Nessuna icona — trascina qui i collegamenti",
                "{0}\nClic: apri · Trascina: ordina · Tasto destro: menu",
                "Controlla aggiornamenti...",
                "Prestazioni e FPS",
                "Limite FPS (30 ~ Illimitato)",
                "Illimitato",
                "Illimitato (max monitor)",
                "Le animazioni usano il tempo reale (dt). Inattivo va automaticamente in pausa.",
                "Modalità fluida (basso consumo / iGPU)",
                "Disattiva sfocatura DWM live e onde animate mantenendo vetro e testo nitido",
                "Aggiornamento automatico (GitHub Releases)",
                "Controlla e installa automaticamente",
                "Mantiene intatti config.json e tutti gli stili (con ripristino .bak)",
                "Frequenza",
                "Ogni 24h", "Ogni 48h", "Settimanale",
                "Mirror di riserva",
                "Usa prima GitHub ufficiale, poi mirror con verifica PE e SHA-256",
                "🔄 Controlla ora", "Controllo...",
                "Attuale: v{0}  ·  Ultimo controllo: {1}", "Mai",
                "GlassDesk · Aggiornamento",
                "Aggiornato a v{0}! Tutti i temi e le impostazioni sono stati mantenuti.",
                "Aggiornamento fallito: versione precedente ripristinata.",
                "Controllo aggiornamenti su GitHub...",
                "Hai già l'ultima versione (v{0})",
                "Versione v{0} disponibile (auto-aggiornamento spento)",
                "Download e verifica di v{0}...",
                "Verificato! Aggiornamento a v{0} e riavvio...",
                "Impossibile raggiungere il server.",
                "Download non riuscito.",
                "Errore SHA-256: aggiornamento annullato.",
                "Verifica integrità non riuscita.",
                "v{0} richiede i permessi di amministratore.",
                "Errore: {0}");

            PutV15(all["vi"],
                "Nhấp: xem tất cả biểu tượng · Kéo: di chuyển",
                "Nhấp để mở/đóng lưới tất cả biểu tượng",
                "Chưa có biểu tượng — kéo thả lối tắt vào đây",
                "{0}\nNhấp: mở & đóng · Kéo: sắp xếp · Chuột phải: menu",
                "Kiểm tra cập nhật...",
                "Hiệu năng & Tốc độ khung hình (FPS)",
                "Giới hạn FPS (30 ~ Không giới hạn)",
                "Không giới hạn",
                "Không giới hạn (tối đa màn hình)",
                "Mọi chuyển động dùng thời gian thực (dt). Tự động ngủ khi đứng yên.",
                "Chế độ mượt (tiết kiệm / iGPU)",
                "Tắt làm mờ DWM trực tiếp và gợn sóng động để giảm tải GPU tối đa",
                "Tự động cập nhật (GitHub Releases)",
                "Tự động kiểm tra và cập nhật ngầm",
                "Giữ nguyên 100% config.json và giao diện cũ (có sao lưu .bak tự hoàn tác)",
                "Tần suất kiểm tra",
                "Mỗi 24 giờ", "Mỗi 48 giờ", "Hàng tuần",
                "Dự phòng máy chủ mirror",
                "Ưu tiên GitHub chính thức, chỉ dùng mirror khi lỗi (kiểm tra PE & SHA-256)",
                "🔄 Kiểm tra ngay", "Đang kiểm tra...",
                "Hiện tại: v{0}  ·  Lần cuối: {1}", "Chưa kiểm tra",
                "GlassDesk · Tự động cập nhật",
                "Đã cập nhật lên v{0}! Toàn bộ giao diện và cài đặt đã được giữ nguyên.",
                "Cập nhật thất bại, đã tự động khôi phục phiên bản cũ.",
                "Đang kiểm tra bản mới trên GitHub...",
                "Bạn đang dùng bản mới nhất (v{0})",
                "Có bản mới v{0} (tự cập nhật đang tắt)",
                "Đang tải và xác minh v{0}...",
                "Đã xác minh! Đang cập nhật v{0} và khởi động lại...",
                "Không thể kết nối máy chủ cập nhật.",
                "Tải xuống thất bại.",
                "Sai mã SHA-256 — đã hủy cập nhật.",
                "Tệp cập nhật không hợp lệ.",
                "Cần quyền Quản trị viên để cài v{0}.",
                "Lỗi kiểm tra: {0}");
        }

        private static Dictionary<string, string> CreateLatinLang(
            string appName, string boxTitle, string lang, string color, string frost, string border,
            string scrollMode, string modeLoop, string modeStatic,
            string manageOrder, string speed, string dir, string width, string corner,
            string refl, string reflOn, string reflLow, string reflMed, string reflHigh,
            string pinDesk, string pinTop, string lockPos,
            string autoCollect, string importWiz, string restoreAll,
            string openBox, string closeBox, string hideDock,
            string startup, string exitApp,
            string bNorm, string bCust, string bFeath, string bBlend,
            string pickerTitle, string pickerBorder, string apply, string cancel, string done,
            string boxEmpty1, string dockEmpty, string newFolder,
            string showDock, string showBox, string resetAll)
        {
            return new Dictionary<string, string>
            {
                {"app_name", appName},
                {"box_title", boxTitle},
                {"menu_language", lang},
                {"menu_color", color},
                {"menu_frost", frost},
                {"menu_border", border},
                {"menu_scroll_mode", scrollMode},
                {"mode_loop", modeLoop},
                {"mode_static", modeStatic},
                {"menu_manage_order", manageOrder},
                {"menu_speed", speed},
                {"menu_direction", dir},
                {"menu_width", width},
                {"menu_corner", corner},
                {"menu_reflection", refl},
                {"menu_tray_refl", refl},
                {"menu_tray_corner", corner},
                {"refl_enable", reflOn},
                {"refl_low", reflLow},
                {"refl_med", reflMed},
                {"refl_high", reflHigh},
                {"pin_desktop", pinDesk},
                {"pin_top", pinTop},
                {"lock_pos", lockPos},
                {"auto_collect", autoCollect},
                {"import_wizard", importWiz},
                {"restore_all", restoreAll},
                {"open_filebox", openBox},
                {"close_filebox", closeBox},
                {"close_filebox_hint", closeBox},
                {"box_btn_close", closeBox},
                {"hide_dock", hideDock},
                {"startup", startup},
                {"exit_app", exitApp},
                {"border_normal", bNorm},
                {"border_custom", bCust},
                {"border_feather", bFeath},
                {"border_blend_menu", bBlend},
                {"picker_color_title", pickerTitle},
                {"picker_border_title", pickerBorder},
                {"apply", apply},
                {"cancel", cancel},
                {"cancel_restore", cancel},
                {"order_title", manageOrder.Replace("...", "")},
                {"order_done", done},
                {"box_empty_1", boxEmpty1},
                {"dock_empty", dockEmpty},
                {"box_btn_new_folder", newFolder},
                {"new_folder_menu", newFolder + "..."},
                {"tray_show_dock", showDock},
                {"tray_show_box", showBox},
                {"tray_reset_all", resetAll}
            };
        }
    }
}
