using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NinaPet
{
    internal sealed class DropStatsWindow : Window
    {
        private sealed class StatsRoot
        {
            public int battles { get; set; }
            public int targetBattles { get; set; }
            public int noTargetBattles { get; set; }
            public int resetBattles { get; set; }
            public int gainEvents { get; set; }
            public Dictionary<string, DropStat> items { get; set; }
        }

        private sealed class DropStat
        {
            public int contentType { get; set; }
            public long contentId { get; set; }
            public int? rarity { get; set; }
            public int events { get; set; }
            public long amountTotal { get; set; }
            public bool target { get; set; }
            public string lastSeen { get; set; }
        }

        private static readonly SolidColorBrush Bg = new SolidColorBrush(Color.FromRgb(30, 30, 30));
        private static readonly SolidColorBrush Panel = new SolidColorBrush(Color.FromRgb(45, 45, 48));
        private static readonly SolidColorBrush Fg = new SolidColorBrush(Color.FromRgb(240, 240, 240));
        private static readonly SolidColorBrush Muted = new SolidColorBrush(Color.FromRgb(170, 170, 170));
        private static readonly SolidColorBrush Accent = new SolidColorBrush(Color.FromRgb(76, 175, 80));
        private static readonly SolidColorBrush Warning = new SolidColorBrush(Color.FromRgb(255, 152, 0));

        private string _statsPath;
        private readonly string _statsDir;
        private readonly string _newStatsPath;
        private readonly string _oldStatsPath;
        private readonly string _legacyStatsPath;
        private readonly string _itemsDir;
        private Button _newTab;
        private Button _oldTab;
        private Button _legacyTab;
        private int _tabIndex;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Dictionary<string, string> _itemNames = new Dictionary<string, string>();
        private readonly Dictionary<string, int> _itemRarities = new Dictionary<string, int>();
        private readonly Dictionary<long, ImageSource> _icons = new Dictionary<long, ImageSource>();
        private TextBlock _summary;
        private StackPanel _list;
        private long _lastWriteTicks = -1;
        private bool _hasLoaded;

        public DropStatsWindow(string statsPath, string itemsDir)
        {
            _statsDir = Path.GetDirectoryName(statsPath) ?? ".";
            _newStatsPath = Path.Combine(_statsDir, "drop_stats_new.json");
            _oldStatsPath = Path.Combine(_statsDir, "drop_stats_old.json");
            _legacyStatsPath = Path.Combine(_statsDir, "drop_stats_legacy.json");
            _statsPath = _newStatsPath;
            _itemsDir = itemsDir;
            Icon = LoadIcon(110001);
            Title = "掉落统计 - 新深渊";
            Width = 880;
            Height = 580;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg;
            Foreground = Fg;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;
            Topmost = true;
            Content = BuildUi();
            RefreshTabStyles();
            LoadItemNames();
            Loaded += delegate { RefreshData(); };
        }

        private UIElement BuildUi()
        {
            var root = new DockPanel { Margin = new Thickness(18) };

            var header = new StackPanel();
            var titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
            };
            titleRow.Children.Add(new Image
            {
                Width = 56,
                Height = 56,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                Source = LoadIcon(110001),
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = "掉落统计",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
            });
            header.Children.Add(titleRow);
            header.Children.Add(new TextBlock
            {
                Text = "新深渊 / 老深渊分开统计；旧版混合数据在“旧数据”页。目标物品会排在前面。打开窗口时读取一次，需要更新请点“刷新”。清空统计只清空当前页并同步游戏内对应统计。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 8),
            });
            var tabRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 6),
            };
            _newTab = MakeTabButton("新深渊", delegate { SwitchStatsTab(0); });
            _oldTab = MakeTabButton("老深渊", delegate { SwitchStatsTab(1); });
            _legacyTab = MakeTabButton("旧数据", delegate { SwitchStatsTab(2); });
            tabRow.Children.Add(_newTab);
            tabRow.Children.Add(_oldTab);
            tabRow.Children.Add(_legacyTab);
            header.Children.Add(tabRow);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var reset = new Button
            {
                Content = "清空统计",
                Width = 90,
                Margin = new Thickness(0, 0, 8, 0),
                Background = Panel,
                Foreground = Fg,
            };
            reset.Click += delegate { ResetStats(); };
            footer.Children.Add(reset);
            var refresh = new Button
            {
                Content = "刷新",
                Width = 80,
                Margin = new Thickness(0, 0, 8, 0),
                Background = Panel,
                Foreground = Fg,
            };
            refresh.Click += delegate { _lastWriteTicks = -1; RefreshData(); };
            footer.Children.Add(refresh);
            var close = new Button
            {
                Content = "关闭",
                Width = 80,
                Background = Panel,
                Foreground = Fg,
            };
            close.Click += delegate { Close(); };
            footer.Children.Add(close);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var content = new StackPanel();
            _summary = new TextBlock
            {
                Foreground = Fg,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            };
            content.Children.Add(_summary);
            content.Children.Add(new TextBlock
            {
                Text = "图标 / 物品 / 品质 / 次数 / 总数量 / 爆率 (出现次数/战斗数) / 最近获得",
                Foreground = Muted,
                Margin = new Thickness(0, 0, 0, 4),
            });
            _list = new StackPanel();
            content.Children.Add(_list);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 10, 0),
                Content = content,
            };
            root.Children.Add(scroll);
            return root;
        }

        private Button MakeTabButton(string text, RoutedEventHandler click)
        {
            var button = new Button
            {
                Content = text,
                Width = 90,
                Margin = new Thickness(0, 0, 8, 0),
                Background = Panel,
                Foreground = Fg,
            };
            button.Click += click;
            return button;
        }

        private void SwitchStatsTab(int index)
        {
            _tabIndex = index;
            _statsPath = index == 0
                ? _newStatsPath
                : index == 1 ? _oldStatsPath : _legacyStatsPath;
            Title = "掉落统计 - " + (index == 0 ? "新深渊" : index == 1 ? "老深渊" : "旧数据");
            _lastWriteTicks = -1;
            _hasLoaded = false;
            RefreshTabStyles();
            RefreshData();
        }

        private void RefreshTabStyles()
        {
            if (_newTab != null) _newTab.Background = _tabIndex == 0 ? Accent : Panel;
            if (_oldTab != null) _oldTab.Background = _tabIndex == 1 ? Accent : Panel;
            if (_legacyTab != null) _legacyTab.Background = _tabIndex == 2 ? Accent : Panel;
        }

        private void LoadItemNames()
        {
            try
            {
                string path = Path.Combine(_itemsDir, "index.json");
                if (!File.Exists(path)) return;
                var map = _json.Deserialize<Dictionary<string, string>>(File.ReadAllText(path, Encoding.UTF8));
                if (map == null) return;
                foreach (var pair in map) _itemNames[pair.Key] = pair.Value;
                string parentDir = Path.GetDirectoryName(_itemsDir);
                string rarityPath = Path.Combine(parentDir ?? _itemsDir, "item_rarities.json");
                if (!File.Exists(rarityPath))
                    rarityPath = Path.Combine(_itemsDir, "item_rarities.json");
                if (File.Exists(rarityPath))
                {
                    var rarityMap = _json.Deserialize<Dictionary<string, int>>(File.ReadAllText(rarityPath, Encoding.UTF8));
                    if (rarityMap != null)
                    {
                        foreach (var pair in rarityMap) _itemRarities[pair.Key] = pair.Value;
                    }
                }
            }
            catch { }
        }

        private void ApplyItemRarities(Dictionary<string, DropStat> items)
        {
            foreach (var item in items.Values)
            {
                if (item == null || item.contentId <= 0) continue;
                int rarity;
                string key = item.contentId.ToString(CultureInfo.InvariantCulture);
                int? directQuality = QualityFromBagId(item.contentId);
                if (directQuality.HasValue)
                    item.rarity = directQuality;
                else if (_itemRarities.TryGetValue(key, out rarity))
                    item.rarity = rarity;
            }
        }

        private static int? QualityFromBagId(long id)
        {
            if (id < 210001 || id > 210438) return null;
            int lastTwo = (int)(id % 100);
            int group = lastTwo / 10;
            int type = lastTwo % 10;
            if (group < 0 || group > 3 || type < 1 || type > 8) return null;
            return group + 1;
        }

        internal void RefreshData()
        {
            try
            {
                if (string.IsNullOrEmpty(_statsPath) || !File.Exists(_statsPath))
                {
                    _summary.Text = "还没有统计文件 " + Path.GetFileName(_statsPath) + "。";
                    if (!_hasLoaded) { _list.Children.Clear(); _hasLoaded = true; }
                    return;
                }
                long ticks = File.GetLastWriteTimeUtc(_statsPath).Ticks;
                if (_hasLoaded && ticks == _lastWriteTicks) return;

                string text;
                using (var fs = new FileStream(_statsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                    text = sr.ReadToEnd();

                StatsRoot root = _json.Deserialize<StatsRoot>(text);
                if (root == null)
                {
                    _summary.Text = "统计文件格式无法解析。";
                    return;
                }
                _lastWriteTicks = ticks;
                _hasLoaded = true;

                if (root.items == null)
                    root.items = new Dictionary<string, DropStat>();
                ApplyItemRarities(root.items);
                var entries = new List<KeyValuePair<string, DropStat>>();
                foreach (var pair in root.items)
                {
                    if (pair.Value != null && (pair.Value.events > 0 || pair.Value.amountTotal > 0))
                        entries.Add(pair);
                }
                int itemCount = entries.Count;
                _summary.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "战斗 {0}  ·  出目标 {1}  ·  未出目标 {2}  ·  目标战斗率 {3:0.00}%  ·  重置 {4}  ·  获得事件 {5}  ·  物品种类 {6}",
                    root.battles, root.targetBattles, root.noTargetBattles,
                    root.battles > 0 ? root.targetBattles * 100.0 / root.battles : 0.0,
                    root.resetBattles, root.gainEvents, itemCount);

                _list.Children.Clear();
                if (entries.Count == 0)
                {
                    _list.Children.Add(new TextBlock
                    {
                        Text = "还没有掉落记录。",
                        Foreground = Muted,
                        Margin = new Thickness(0, 12, 0, 0),
                    });
                    return;
                }

                entries.Sort(delegate(KeyValuePair<string, DropStat> a, KeyValuePair<string, DropStat> b)
                {
                    int qualityCompare = QualityGroupOrder(b.Value.rarity).CompareTo(QualityGroupOrder(a.Value.rarity));
                    if (qualityCompare != 0) return qualityCompare;
                    int targetCompare = b.Value.target.CompareTo(a.Value.target);
                    if (targetCompare != 0) return targetCompare;
                    int seenCompare = string.CompareOrdinal(b.Value.lastSeen ?? "", a.Value.lastSeen ?? "");
                    if (seenCompare != 0) return seenCompare;
                    int eventsCompare = b.Value.events.CompareTo(a.Value.events);
                    if (eventsCompare != 0) return eventsCompare;
                    return a.Value.contentId.CompareTo(b.Value.contentId);
                });

                int entryIndex = 0;
                while (entryIndex < entries.Count)
                {
                    int? groupRarity = entries[entryIndex].Value.rarity;
                    int groupEnd = entryIndex + 1;
                    while (groupEnd < entries.Count
                        && Nullable.Equals(entries[groupEnd].Value.rarity, groupRarity))
                        groupEnd++;
                    Brush groupBrush = RarityBrush(groupRarity);
                    var group = new Expander
                    {
                        IsExpanded = true,
                        Foreground = groupBrush,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        Margin = new Thickness(0, 8, 0, 4),
                    };
                    group.Header = new TextBlock
                    {
                        Text = "品质：" + QualityGroupLabel(groupRarity)
                            + "（" + (groupEnd - entryIndex).ToString(CultureInfo.InvariantCulture) + "）",
                        Foreground = groupBrush,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 14,
                    };
                    var groupContent = new StackPanel();
                    for (; entryIndex < groupEnd; entryIndex++)
                        groupContent.Children.Add(BuildRow(entries[entryIndex].Value, root.battles));
                    group.Content = groupContent;
                    _list.Children.Add(group);
                }
            }
            catch (Exception e)
            {
                _summary.Text = "读取掉落统计失败：" + e.Message;
            }
        }

        private void ResetStats()
        {
            try
            {
                if (string.IsNullOrEmpty(_statsPath))
                {
                    MessageBox.Show(this, "找不到 drop_stats.json 路径。", "清空统计", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var answer = MessageBox.Show(
                    this,
                    "确定清空所有掉落统计吗？\n战斗次数、物品记录和爆率都会归零。",
                    "清空统计",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (answer != MessageBoxResult.Yes) return;

                var empty = new StatsRoot { items = new Dictionary<string, DropStat>() };
                string json = _json.Serialize(empty);
                string tmp = _statsPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_statsPath)) File.Replace(tmp, _statsPath, null);
                else File.Move(tmp, _statsPath);

                string marker = Path.Combine(
                    Path.GetDirectoryName(_statsPath),
                    Path.GetFileNameWithoutExtension(_statsPath) + "_reset.txt");
                File.WriteAllText(marker, DateTime.Now.ToString("o"), new UTF8Encoding(false));
                _lastWriteTicks = -1;
                _hasLoaded = false;
                RefreshData();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "清空失败：" + e.Message, "清空统计", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static int QualityGroupOrder(int? rarity)
        {
            if (!rarity.HasValue) return -1;
            switch (rarity.Value)
            {
                case 5: return 5;
                case 4: return 4;
                case 3: return 3;
                case 2: return 2;
                case 1: return 1;
                case 0: return 0;
                default: return rarity.Value;
            }
        }

        private static string QualityGroupLabel(int? rarity)
        {
            if (!rarity.HasValue) return "未知";
            return RarityLabel(rarity);
        }

        private UIElement BuildRow(DropStat item, int battles)
        {
            var row = new Border
            {
                Background = item.target ? new SolidColorBrush(Color.FromArgb(45, 76, 175, 80)) : Panel,
                BorderBrush = item.target ? Accent : new SolidColorBrush(Color.FromRgb(70, 70, 75)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 4, 8, 4),
                Margin = new Thickness(0, 0, 0, 3),
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

            var icon = new Image
            {
                Width = 30,
                Height = 30,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Source = LoadIcon(item.contentId),
            };
            var iconBox = new Border
            {
                Width = 34,
                Height = 34,
                Background = new SolidColorBrush(Color.FromRgb(37, 37, 40)),
                Child = icon,
                Margin = new Thickness(0, 0, 4, 0),
            };
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            string id = item.contentId.ToString(CultureInfo.InvariantCulture);
            string name = ResolveItemName(item, id);
            var nameBlock = new TextBlock
            {
                Text = (item.target ? "★ " : "") + name + "  (" + item.contentType + ":" + item.contentId + ")",
                Foreground = item.target ? Accent : Fg,
                FontWeight = item.target ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0),
            };
            Grid.SetColumn(nameBlock, 1);
            grid.Children.Add(nameBlock);

            var rarityBlock = new TextBlock
            {
                Text = RarityLabel(item.rarity),
                Foreground = RarityBrush(item.rarity),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetColumn(rarityBlock, 2);
            grid.Children.Add(rarityBlock);

            var events = new TextBlock
            {
                Text = item.events.ToString(CultureInfo.InvariantCulture),
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(events, 3);
            grid.Children.Add(events);

            var amount = new TextBlock
            {
                Text = item.amountTotal.ToString(CultureInfo.InvariantCulture),
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(amount, 4);
            grid.Children.Add(amount);

            double rate = battles > 0 ? item.events * 100.0 / battles : 0.0;
            var rateBlock = new TextBlock
            {
                Text = rate.ToString("0.00", CultureInfo.InvariantCulture) + "%",
                Foreground = item.target ? Accent : Fg,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(rateBlock, 5);
            grid.Children.Add(rateBlock);

            var seen = new TextBlock
            {
                Text = string.IsNullOrEmpty(item.lastSeen) ? "-" : item.lastSeen,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            Grid.SetColumn(seen, 6);
            grid.Children.Add(seen);

            row.Child = grid;
            return row;
        }

        private string ResolveItemName(DropStat item, string id)
        {
            if (item.contentType == 165 && item.contentId == 0) return "深渊币";
            string name;
            if (_itemNames.TryGetValue(id, out name) && !string.IsNullOrEmpty(name)) return name;
            return "未收录名称";
        }

        private static string RarityLabel(int? rarity)
        {
            if (!rarity.HasValue) return "—";
            switch (rarity.Value)
            {
                case 0: return "无";
                case 1: return "银";
                case 2: return "紫";
                case 3: return "金";
                case 4: return "红";
                case 5: return "专属";
                default: return "?";
            }
        }

        private static Brush RarityBrush(int? rarity)
        {
            if (!rarity.HasValue) return Muted;
            switch (rarity.Value)
            {
                case 1: return new SolidColorBrush(Color.FromRgb(190, 200, 210));
                case 2: return new SolidColorBrush(Color.FromRgb(190, 130, 240));
                case 3: return new SolidColorBrush(Color.FromRgb(230, 193, 90));
                case 4: return new SolidColorBrush(Color.FromRgb(240, 106, 106));
                case 5: return new SolidColorBrush(Color.FromRgb(255, 120, 180));
                default: return Muted;
            }
        }

        private ImageSource LoadIcon(long id)
        {
            if (_icons.ContainsKey(id)) return _icons[id];
            ImageSource image = null;
            try
            {
                string iconName = id == 0 ? "coin.png" : id.ToString(CultureInfo.InvariantCulture) + ".png";
                string path = Path.Combine(_itemsDir, iconName);
                if (!File.Exists(path))
                {
                    string itemName;
                    if (_itemNames.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out itemName)
                        && !string.IsNullOrEmpty(itemName)
                        && itemName.Contains("袋"))
                        path = Path.Combine(_itemsDir, "bag.png");
                }
                if (File.Exists(path))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(path, UriKind.Absolute);
                    bitmap.DecodePixelWidth = 64;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    image = bitmap;
                }
            }
            catch { }
            _icons[id] = image;
            return image;
        }
    }
}
