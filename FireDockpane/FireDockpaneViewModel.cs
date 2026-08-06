using ArcGIS.Core.Data;
using ArcGIS.Desktop.Catalog;
using ArcGIS.Desktop.Core;
using ArcGIS.Desktop.Core.Geoprocessing;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Mapping;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Input;

namespace Yangın
{
    internal class FireDockpaneViewModel : DockPane
    {
        private const string _dockPaneID = "Yangın_FireDockpane";

        protected FireDockpaneViewModel()
        {
            SelectedSource = _selectedSource; // varsayilan kaynagin NIR/SWIR degerlerini ilk acilista doldur
            RefreshLayers();
        }

        internal static void Show()
        {
            DockPane pane = FrameworkApplication.DockPaneManager.Find(_dockPaneID);
            if (pane == null)
                return;
            pane.Activate();
        }

        private string _heading = "Yangın Analizi";
        public string Heading
        {
            get => _heading;
            set => SetProperty(ref _heading, value);
        }

        private static readonly Dictionary<string, (int nir, int swir)> SourceDefaults = new()
        {
            ["Sentinel-2"] = (4, 6),
            ["Landsat 8/9"] = (5, 7),
            ["Landsat 4/5/7"] = (4, 6),
            ["MODIS"] = (2, 7),
            ["VIIRS"] = (7, 11),
        };

        public ObservableCollection<string> Sources { get; } = new ObservableCollection<string>
        {
            "Sentinel-2", "Landsat 8/9", "Landsat 4/5/7", "MODIS", "VIIRS", "Özel"
        };

        private string _selectedSource = "Sentinel-2";
        public string SelectedSource
        {
            get => _selectedSource;
            set
            {
                SetProperty(ref _selectedSource, value);
                if (value == "Özel")
                    AutoDetect = false;
                else if (SourceDefaults.TryGetValue(value ?? string.Empty, out var d))
                {
                    NirBand = d.nir;
                    SwirBand = d.swir;
                }
            }
        }

        private bool _autoDetect = true;
        public bool AutoDetect
        {
            get => _autoDetect;
            set => SetProperty(ref _autoDetect, value);
        }

        private static string ToPytSourceKey(string source) => source == "Özel" ? "Ozel" : source;

        public ObservableCollection<RasterLayer> RasterLayers { get; } = new ObservableCollection<RasterLayer>();

        private RasterLayer _selectedPreRaster;
        public RasterLayer SelectedPreRaster
        {
            get => _selectedPreRaster;
            set
            {
                SetProperty(ref _selectedPreRaster, value);
                if (value != null)
                    _ = ResolveAndDisplayPathAsync(value, isPre: true);
            }
        }

        private RasterLayer _selectedPostRaster;
        public RasterLayer SelectedPostRaster
        {
            get => _selectedPostRaster;
            set
            {
                SetProperty(ref _selectedPostRaster, value);
                if (value != null)
                    _ = ResolveAndDisplayPathAsync(value, isPre: false);
            }
        }

        private async System.Threading.Tasks.Task ResolveAndDisplayPathAsync(RasterLayer layer, bool isPre)
        {
            string path = await QueuedTask.Run(() => ResolveRasterCatalogPath(layer, layer.Name));
            if (isPre)
                PreRasterPath = path;
            else
                PostRasterPath = path;
        }

        // Katman haritada gorunen "layer.Name" GP araci tarafindan cozulemiyordu (Faz 6 kullanici testinde dogrulandi);
        // gercek raster veri kaynagi yolu icin ArcGIS.Core.Data uzerinden Dataset.GetPath() gerekiyor.
        private static string ResolveRasterCatalogPath(RasterLayer layer, string fallback)
        {
            if (layer == null)
                return fallback;

            try
            {
                using var raster = layer.GetRaster();
                using var dataset = raster?.GetRasterDataset();
                var uri = dataset?.GetPath();
                return uri != null ? uri.LocalPath : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        private string _preRasterPath;
        public string PreRasterPath
        {
            get => _preRasterPath;
            set => SetProperty(ref _preRasterPath, value);
        }

        private string _postRasterPath;
        public string PostRasterPath
        {
            get => _postRasterPath;
            set => SetProperty(ref _postRasterPath, value);
        }

        private int _nirBand;
        public int NirBand
        {
            get => _nirBand;
            set => SetProperty(ref _nirBand, value);
        }

        private int _swirBand;
        public int SwirBand
        {
            get => _swirBand;
            set => SetProperty(ref _swirBand, value);
        }

        private double _threshold = 0.10;
        public double Threshold => _threshold;

        private string _thresholdText = "0.10";
        public string ThresholdText
        {
            get => _thresholdText;
            set
            {
                SetProperty(ref _thresholdText, value);
                string normalized = (value ?? string.Empty).Trim().Replace(',', '.');
                if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                    _threshold = parsed;
            }
        }

        private string _outputPath;
        public string OutputPath
        {
            get => _outputPath;
            set => SetProperty(ref _outputPath, value);
        }

        private string _statusText = "Hazır.";
        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set => SetProperty(ref _isRunning, value);
        }

        private ICommand _refreshLayersCommand;
        public ICommand RefreshLayersCommand =>
            _refreshLayersCommand ??= new RelayCommand(() => RefreshLayers(), () => !IsRunning);

        private ICommand _browsePreRasterCommand;
        public ICommand BrowsePreRasterCommand =>
            _browsePreRasterCommand ??= new RelayCommand(() => BrowseRaster(isPre: true), () => !IsRunning);

        private ICommand _browsePostRasterCommand;
        public ICommand BrowsePostRasterCommand =>
            _browsePostRasterCommand ??= new RelayCommand(() => BrowseRaster(isPre: false), () => !IsRunning);

        private ICommand _browseOutputCommand;
        public ICommand BrowseOutputCommand =>
            _browseOutputCommand ??= new RelayCommand(() => BrowseOutput(), () => !IsRunning);

        private ICommand _runCommand;
        public ICommand RunCommand =>
            _runCommand ??= new RelayCommand(() => Run(), () => !IsRunning);

        private ICommand _showInfoCommand;
        public ICommand ShowInfoCommand =>
            _showInfoCommand ??= new RelayCommand(() => ShowInfo());

        private static void ShowInfo()
        {
            var win = new FireInfoWindow { Owner = FrameworkApplication.Current.MainWindow };
            win.ShowDialog();
        }

        private async void RefreshLayers()
        {
            var layers = await QueuedTask.Run(() =>
                MapView.Active?.Map.GetLayersAsFlattenedList().OfType<RasterLayer>().ToList()
                ?? new System.Collections.Generic.List<RasterLayer>());

            RasterLayers.Clear();
            foreach (var layer in layers)
                RasterLayers.Add(layer);
        }

        private void BrowseRaster(bool isPre)
        {
            var dlg = new OpenItemDialog
            {
                Title = isPre ? "Yangın öncesi raster seç" : "Yangın sonrası raster seç",
                Filter = ItemFilters.Rasters,
                MultiSelect = false
            };

            if (dlg.ShowDialog() != true || dlg.Items == null || !dlg.Items.Any())
                return;

            var path = dlg.Items.First().Path;
            if (isPre)
            {
                SelectedPreRaster = null;
                PreRasterPath = path;
            }
            else
            {
                SelectedPostRaster = null;
                PostRasterPath = path;
            }
        }

        private void BrowseOutput()
        {
            var dlg = new SaveItemDialog
            {
                Title = "Çıktı yanmış alan poligonu",
                Filter = ItemFilters.FeatureClasses_All,
                OverwritePrompt = true
            };

            if (dlg.ShowDialog() != true)
                return;

            OutputPath = dlg.FilePath;
        }

        private async void Run()
        {
            if (!ValidateInputs(out string validationError))
            {
                StatusText = validationError;
                return;
            }

            IsRunning = true;
            StatusText = "Analiz çalıştırılıyor...";

            try
            {
                string addinDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string pytPath = Path.Combine(addinDir, "Toolboxes", "FireExtraction.pyt");

                if (!File.Exists(pytPath))
                {
                    StatusText = "FireExtraction.pyt bulunamadı: " + pytPath;
                    return;
                }

                string toolPath = pytPath + "\\ExtractBurnedArea";

                await QueuedTask.Run(async () =>
                {
                    string prePath = ResolveRasterCatalogPath(SelectedPreRaster, PreRasterPath);
                    string postPath = ResolveRasterCatalogPath(SelectedPostRaster, PostRasterPath);

                    var args = Geoprocessing.MakeValueArray(
                        prePath, postPath, ToPytSourceKey(SelectedSource), NirBand, SwirBand, AutoDetect, Threshold, OutputPath);
                    var env = Geoprocessing.MakeEnvironmentArray(overwriteoutput: true);

                    var result = await Geoprocessing.ExecuteToolAsync(
                        toolPath, args, env, null, null, GPExecuteToolFlags.AddOutputsToMap);

                    if (result.IsFailed)
                    {
                        string msg = string.Join(Environment.NewLine, result.Messages.Select(m => m.Text));
                        if (string.IsNullOrWhiteSpace(msg))
                            msg = "Araç başarısız oldu.";

                        bool isLicenseIssue =
                            msg.IndexOf("Spatial Analyst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            msg.IndexOf("License", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            msg.IndexOf("isLicensed", StringComparison.OrdinalIgnoreCase) >= 0;

                        StatusText = isLicenseIssue
                            ? "Spatial Analyst lisansı bulunamadı. ArcGIS Pro lisansınızda Spatial Analyst uzantısının etkin olduğundan emin olun."
                            : "Hata: " + msg;
                    }
                    else
                    {
                        double? totalHa = SumBurnedArea(OutputPath);
                        string areaText = totalHa.HasValue
                            ? $"Tamamlandı. Toplam yanmış alan: {totalHa.Value:0.##} ha"
                            : "Tamamlandı: " + OutputPath;

                        string gpLog = string.Join(Environment.NewLine, result.Messages.Select(m => m.Text));
                        StatusText = string.IsNullOrWhiteSpace(gpLog)
                            ? areaText
                            : areaText + Environment.NewLine + Environment.NewLine + gpLog;
                    }
                });
            }
            catch (Exception ex)
            {
                StatusText = "Beklenmeyen hata: " + ex.Message;
            }
            finally
            {
                IsRunning = false;
            }
        }

        private bool ValidateInputs(out string error)
        {
            if (string.IsNullOrWhiteSpace(PreRasterPath) || string.IsNullOrWhiteSpace(PostRasterPath))
            {
                error = "Yangın öncesi ve sonrası raster seçilmeli.";
                return false;
            }
            if (NirBand <= 0 || SwirBand <= 0)
            {
                error = "NIR ve SWIR band numaraları 0'dan büyük olmalı.";
                return false;
            }
            if (NirBand == SwirBand)
            {
                error = "NIR ve SWIR band numaraları aynı olamaz.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(OutputPath))
            {
                error = "Çıktı yolu belirtilmeli.";
                return false;
            }

            error = null;
            return true;
        }

        // AddOutputsToMap ile eklenen ciktiyi harita katmanlarindan adiyla bulup Area_ha alanini toplar.
        // Path cozmeye ugrasmiyor: cikti workspace-nitelikli olsun ya da default gdb'ye goreli olsun,
        // Pro zaten katmani haritaya eklemis oluyor.
        private static double? SumBurnedArea(string outputPath)
        {
            string targetName = System.IO.Path.GetFileNameWithoutExtension(outputPath);
            var featureLayer = MapView.Active?.Map.GetLayersAsFlattenedList()
                .OfType<FeatureLayer>()
                .FirstOrDefault(l => string.Equals(l.Name, targetName, StringComparison.OrdinalIgnoreCase));

            if (featureLayer == null)
                return null;

            using var table = featureLayer.GetTable();
            var qf = new QueryFilter { SubFields = "Area_ha" };
            using var cursor = table.Search(qf, true);

            double total = 0;
            while (cursor.MoveNext())
            {
                using var row = cursor.Current;
                var value = row["Area_ha"];
                if (value != null && value != DBNull.Value)
                    total += Convert.ToDouble(value);
            }
            return total;
        }
    }

    internal class FireDockpane_ShowButton : Button
    {
        protected override void OnClick()
        {
            FireDockpaneViewModel.Show();
        }
    }
}
