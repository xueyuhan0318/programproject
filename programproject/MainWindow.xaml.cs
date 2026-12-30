using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;
using System.IO;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace programproject
{
    public partial class MainWindow : Window
    {
        private readonly string waterQualityURL = "";
        private const string AllOption = "（全部）";

        private static readonly HttpClient _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private List<WaterQualityData> waterDataList = new List<WaterQualityData>();
        private bool isUpdatingFilters = false;

        private string selectedChartType = "Column";
        private string selectedChartTypeName = "直條圖 (Column)";

        private readonly Dictionary<string, string> chartFields = new Dictionary<string, string>
        {
            { "CTSI", "CTSI (優養指數)" },
            { "pH", "pH" },
            { "WaterTemp", "水溫 (℃)" },
            { "AirTemp", "氣溫 (℃)" },
            { "DO", "溶氧 (mg/L)" },
            { "DOsaturation", "溶氧飽和度 (%)" },
            { "Turbidity", "濁度 (NTU)" },
            { "SD", "透明度 (m)" },
            { "EC", "導電度" },
            { "SS", "懸浮固體 (mg/L)" },
            { "TH", "總硬度 (mg/L)" },
            { "COD", "COD (mg/L)" },
            { "TOC", "總有機碳 (mg/L)" },
            { "TN", "總氮 (mg/L)" },
            { "TP", "總磷 (mg/L)" },
            { "NH3-N", "氨氮 (mg/L)" },
            { "Chla", "葉綠素a (μg/L)" }
        };

        public MainWindow()
        {
            InitializeComponent();
            UrlTextBox.Text = waterQualityURL;
            InitializeFieldCheckBoxes();
            InitializeFilterComboBoxes();
        }

        private void InitializeFilterComboBoxes()
        {
            isUpdatingFilters = true;
            CountyComboBox.ItemsSource = new List<string> { AllOption };
            CountyComboBox.SelectedIndex = 0;
            DamComboBox.ItemsSource = new List<string> { AllOption };
            DamComboBox.SelectedIndex = 0;
            isUpdatingFilters = false;
        }

        private void InitializeFieldCheckBoxes()
        {
            FieldWrapPanel.Children.Clear();

            foreach (var field in chartFields)
            {
                CheckBox cb = new CheckBox
                {
                    Content = field.Value,
                    Tag = field.Key,
                    Margin = new Thickness(8, 4, 12, 4),
                    FontSize = 13,
                    FontWeight = FontWeights.Normal,
                    IsChecked = (field.Key == "CTSI" || field.Key == "TN")
                };

                cb.Checked += FieldCheckBox_Changed;
                cb.Unchecked += FieldCheckBox_Changed;
                FieldWrapPanel.Children.Add(cb);
            }
        }

        /// <summary>
        /// 載入資料後更新「縣市」與「水庫」下拉選單
        /// </summary>
        private void PopulateFilterOptions()
        {
            isUpdatingFilters = true;

            var counties = waterDataList
                .Select(d => d.county)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct()
                .OrderBy(c => c)
                .ToList();
            counties.Insert(0, AllOption);

            CountyComboBox.ItemsSource = counties;
            CountyComboBox.SelectedIndex = 0;

            UpdateDamComboBoxOptions(AllOption);

            isUpdatingFilters = false;
        }

        /// <summary>
        /// 依據選擇的縣市更新「水庫」下拉選單選項
        /// </summary>
        private void UpdateDamComboBoxOptions(string selectedCounty)
        {
            IEnumerable<WaterQualityData> source = waterDataList;
            if (!string.IsNullOrEmpty(selectedCounty) && selectedCounty != AllOption)
            {
                source = source.Where(d => d.county == selectedCounty);
            }

            var dams = source
                .Select(d => d.damname)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .OrderBy(name => name)
                .ToList();
            dams.Insert(0, AllOption);

            DamComboBox.ItemsSource = dams;
            DamComboBox.SelectedIndex = 0;
        }

        private void CountyComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isUpdatingFilters || waterDataList.Count == 0) return;

            isUpdatingFilters = true;
            string selectedCounty = CountyComboBox.SelectedItem?.ToString() ?? AllOption;
            UpdateDamComboBoxOptions(selectedCounty);
            isUpdatingFilters = false;

            UpdateLeftJsonView();
            UpdateChart();
            UpdateStatusBar();
        }

        private void DamComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isUpdatingFilters || waterDataList.Count == 0) return;

            UpdateLeftJsonView();
            UpdateChart();
            UpdateStatusBar();
        }

        private async void GetDataButton_Click(object sender, RoutedEventArgs e)
        {
            string url = UrlTextBox.Text.Trim();
            GetDataButton.IsEnabled = false;
            LoadingOverlay.Visibility = Visibility.Visible;
            StatusTextBlock.Text = "正在讀取水庫水質資料...";

            try
            {
                var result = await GetWaterQualityAsync(url);
                waterDataList = result.Data;

                // 預設不顯示全部 JSON，等到使用者操作下拉選單後才顯示
                ContentTextBox.Text = "已載入資料！\n請從右側上方的「縣市」或「水庫」下拉選單選擇要檢視的範圍。";

                // 填充下拉選單並更新圖表
                PopulateFilterOptions();
                UpdateChart();
                UpdateStatusBar(result.Source);
            }
            catch (Exception ex)
            {
                ContentTextBox.Text = $"讀取發生未預期錯誤：\n{ex.Message}";
                StatusTextBlock.Text = $"讀取失敗：{ex.Message}";
            }
            finally
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                GetDataButton.IsEnabled = true;
            }
        }

        private async Task<(List<WaterQualityData> Data, string RawJson, string Source)> GetWaterQualityAsync(string url)
        {
            string fallbackFilePath = "data_4.json";

            if (!string.IsNullOrWhiteSpace(url))
            {
                try
                {
                    string responseText = await _httpClient.GetStringAsync(url);

                    if (responseText.TrimStart().StartsWith("["))
                    {
                        var list = JsonSerializer.Deserialize<List<WaterQualityData>>(responseText, _jsonOptions);
                        if (list != null && list.Count > 0)
                        {
                            string prettyJson = JsonSerializer.Serialize(list, _jsonOptions);
                            return (list, prettyJson, "即時 API");
                        }
                    }
                    else
                    {
                        StatusTextBlock.Text = "API 回傳內容非預期陣列，準備讀取本機 data_4.json...";
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
                {
                    StatusTextBlock.Text = $"API 串接失敗 ({ex.Message})，準備讀取本機 data_4.json...";
                }
            }

            if (File.Exists(fallbackFilePath))
            {
                string localJson = await File.ReadAllTextAsync(fallbackFilePath);
                var localList = JsonSerializer.Deserialize<List<WaterQualityData>>(localJson, _jsonOptions)
                                ?? new List<WaterQualityData>();
                return (localList, localJson, "本機預設 data_4.json");
            }

            LoadingOverlay.Visibility = Visibility.Collapsed;

            MessageBoxResult result = MessageBox.Show(
                "尚未設定 API 或無法連線，且在預設路徑找不到 data_4.json。\n\n是否手動選取您專案目錄下的 data_4.json 檔案？",
                "找不到預設檔案",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information);

            if (result == MessageBoxResult.OK)
            {
                OpenFileDialog openFileDialog = new OpenFileDialog
                {
                    Title = "請選擇 data_4.json 檔案",
                    Filter = "JSON 檔案 (*.json)|*.json|所有檔案 (*.*)|*.*",
                    FileName = "data_4.json"
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    string selectedJson = await File.ReadAllTextAsync(openFileDialog.FileName);
                    var selectedList = JsonSerializer.Deserialize<List<WaterQualityData>>(selectedJson, _jsonOptions)
                                       ?? new List<WaterQualityData>();

                    return (selectedList, selectedJson, $"手動選取 ({Path.GetFileName(openFileDialog.FileName)})");
                }
            }

            throw new FileNotFoundException("已取消選取本機 data_4.json 檔案。");
        }

        private void ChartTypeRadioButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton rb && rb.Tag is string chartType)
            {
                selectedChartType = chartType;
                selectedChartTypeName = rb.Content?.ToString() ?? chartType;

                if (StatusTextBlock == null) return;

                if (waterDataList.Count > 0)
                {
                    UpdateChart();
                    UpdateStatusBar();
                }
                else
                {
                    StatusTextBlock.Text = $"已切換圖表類型為：{selectedChartTypeName}（尚未載入資料）";
                }
            }
        }

        private void FieldCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (waterDataList.Count == 0)
            {
                StatusTextBlock.Text = $"已更新顯示欄位選擇：{GetSelectedFieldNamesText()}（尚未載入資料）";
                return;
            }

            UpdateChart();
            UpdateStatusBar();
        }

        /// <summary>
        /// 取得經過「縣市」與「水庫」下拉選單篩選後的資料集合
        /// </summary>
        private List<WaterQualityData> GetFilteredData()
        {
            IEnumerable<WaterQualityData> query = waterDataList;

            string selectedCounty = CountyComboBox.SelectedItem?.ToString() ?? AllOption;
            string selectedDam = DamComboBox.SelectedItem?.ToString() ?? AllOption;

            if (selectedCounty != AllOption)
                query = query.Where(d => d.county == selectedCounty);

            if (selectedDam != AllOption)
                query = query.Where(d => d.damname == selectedDam);

            return query.ToList();
        }

        /// <summary>
        /// 依據下拉選單篩選結果更新左側 JSON 顯示區
        /// </summary>
        private void UpdateLeftJsonView()
        {
            string selectedCounty = CountyComboBox.SelectedItem?.ToString() ?? AllOption;
            string selectedDam = DamComboBox.SelectedItem?.ToString() ?? AllOption;

            if (selectedCounty == AllOption && selectedDam == AllOption)
            {
                ContentTextBox.Text = "請從右側上方的「縣市」或「水庫」下拉選單選擇要檢視的範圍。";
                return;
            }

            var filteredData = GetFilteredData();
            if (filteredData.Count == 0)
            {
                ContentTextBox.Text = "目前篩選條件下沒有符合的資料。";
                return;
            }

            ContentTextBox.Text = JsonSerializer.Serialize(filteredData, _jsonOptions);
        }

        private void UpdateChart()
        {
            var filteredData = GetFilteredData();

            if (filteredData.Count == 0)
            {
                WaterChart.Series = new SeriesCollection();
                WaterChart.AxisX[0].Labels = new List<string>();
                WaterChart.Width = 800;
                return;
            }

            var selectedCheckBoxes = FieldWrapPanel.Children
                .OfType<CheckBox>()
                .Where(cb => cb.IsChecked == true)
                .ToList();

            if (selectedCheckBoxes.Count == 0)
            {
                WaterChart.Series = new SeriesCollection();
                WaterChart.AxisX[0].Labels = new List<string>();
                return;
            }

            var selectedKeys = selectedCheckBoxes
                .Select(cb => cb.Tag?.ToString() ?? string.Empty)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var filteredLabels = filteredData
                .Where(d => selectedKeys.Contains(d.itemengabbreviation))
                .Select(d => d.DisplayLabel)
                .Distinct()
                .ToList();

            // 每個站點給 65px 寬度，搭配 ScrollViewer 可順暢捲動查看全部站點
            WaterChart.Width = Math.Max(800, filteredLabels.Count * 65);
            WaterChart.AxisX[0].Labels = filteredLabels;

            SeriesCollection seriesCollection = new SeriesCollection();

            foreach (var cb in selectedCheckBoxes)
            {
                string fieldKey = cb.Tag?.ToString() ?? string.Empty;
                string fieldTitle = cb.Content?.ToString() ?? fieldKey;

                var valueList = filteredLabels.Select(label =>
                {
                    var match = filteredData.FirstOrDefault(d =>
                        d.DisplayLabel == label &&
                        string.Equals(d.itemengabbreviation, fieldKey, StringComparison.OrdinalIgnoreCase));
                    return match != null ? match.GetNumericValue() : 0;
                }).ToList();

                var values = new ChartValues<double>(valueList);

                Series series = selectedChartType switch
                {
                    "Column" => new ColumnSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    "StackedColumn" => new StackedColumnSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    "Scatter" => new ScatterSeries
                    {
                        Title = fieldTitle,
                        Values = values
                    },
                    _ => new LineSeries
                    {
                        Title = fieldTitle,
                        Values = values,
                        PointGeometrySize = 6,
                        LineSmoothness = 0.2
                    }
                };

                seriesCollection.Add(series);
            }

            WaterChart.Series = seriesCollection;
        }

        private void UpdateStatusBar(string? source = null)
        {
            string selectedCounty = CountyComboBox.SelectedItem?.ToString() ?? AllOption;
            string selectedDam = DamComboBox.SelectedItem?.ToString() ?? AllOption;
            int filteredCount = GetFilteredData().Count;
            string prefix = string.IsNullOrEmpty(source) ? "" : $"[{source}] ";

            StatusTextBlock.Text =
                $"{prefix}篩選後 {filteredCount} / {waterDataList.Count} 筆 | 縣市：{selectedCounty} | 水庫：{selectedDam} | 圖表：{selectedChartTypeName} | 指標：{GetSelectedFieldNamesText()}";
        }

        private string GetSelectedFieldNamesText()
        {
            var names = FieldWrapPanel.Children
                .OfType<CheckBox>()
                .Where(cb => cb.IsChecked == true)
                .Select(cb => cb.Content?.ToString())
                .Where(name => !string.IsNullOrEmpty(name))
                .ToList();

            return names.Count > 0 ? string.Join("、", names) : "（無）";
        }
    }
}