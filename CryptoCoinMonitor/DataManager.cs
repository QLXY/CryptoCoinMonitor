using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CryptoCoinMonitor
{
    public class DataManager
    {
        private readonly string _baseDataPath;
        private readonly object _lockObject = new object();
        private List<PriceRecord> _buffer = new List<PriceRecord>();
        private DateTime _lastFlushTime = DateTime.Now;
        private readonly int _flushIntervalSeconds = 60; // 每60秒写入一次
        private readonly int _maxBufferSize = 3600; // 最多缓冲3600条记录

        public DataManager()
        {
            _baseDataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PriceData");

            // 确保基础目录存在
            if (!Directory.Exists(_baseDataPath))
            {
                Directory.CreateDirectory(_baseDataPath);
            }
        }

        public void AddPriceRecord(PriceRecord record)
        {
            lock (_lockObject)
            {
                _buffer.Add(record);

                // 检查是否需要写入
                if (_buffer.Count >= _maxBufferSize ||
                    (DateTime.Now - _lastFlushTime).TotalSeconds >= _flushIntervalSeconds)
                {
                    FlushBuffer();
                }
            }
        }

        public void FlushBuffer()
        {
            lock (_lockObject)
            {
                if (_buffer.Count == 0) return;

                try
                {
                    // 按年月和币种分组
                    var groupedRecords = _buffer
                        .GroupBy(r => new
                        {
                            Year = r.Timestamp.Year,
                            Month = r.Timestamp.Month,
                            r.CoinType
                        });

                    foreach (var group in groupedRecords)
                    {
                        SaveRecordsToFile(group.Key.Year, group.Key.Month, group.Key.CoinType, group.ToList());
                    }

                    _buffer.Clear();
                    _lastFlushTime = DateTime.Now;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"数据写入失败: {ex.Message}");
                }
            }
        }

        private void SaveRecordsToFile(int year, int month, string coinType, List<PriceRecord> records)
        {
            try
            {
                // 创建文件夹路径: PriceData/2024/01/
                string folderPath = Path.Combine(_baseDataPath, year.ToString(), month.ToString("D2"));

                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }

                // 创建文件名: PriceData/2024/01/BTC_20240101.csv
                string fileName = $"{coinType}_{year}{month:D2}.csv";
                string filePath = Path.Combine(folderPath, fileName);

                bool fileExists = File.Exists(filePath);

                using (var writer = new StreamWriter(filePath, true, Encoding.UTF8))
                {
                    // 如果文件不存在，写入表头
                    if (!fileExists)
                    {
                        writer.WriteLine("Timestamp,Date,Time,Price,High24h,Low24h,Change24h");
                    }

                    // 写入数据行
                    foreach (var record in records.OrderBy(r => r.Timestamp))
                    {
                        string line = string.Format(CultureInfo.InvariantCulture,
                            "{0:yyyy-MM-dd HH:mm:ss},{0:yyyy-MM-dd},{0:HH:mm:ss},{1},{2},{3},{4}",
                            record.Timestamp,
                            record.Price.HasValue ? record.Price.Value.ToString("F2", CultureInfo.InvariantCulture) : "",
                            record.High24h.HasValue ? record.High24h.Value.ToString("F2", CultureInfo.InvariantCulture) : "",
                            record.Low24h.HasValue ? record.Low24h.Value.ToString("F2", CultureInfo.InvariantCulture) : "",
                            record.Change24h.HasValue ? record.Change24h.Value.ToString("F2", CultureInfo.InvariantCulture) : ""
                        );
                        writer.WriteLine(line);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"保存文件失败: {ex.Message}");
            }
        }

        public string GetBaseDataPath()
        {
            return _baseDataPath;
        }

        public int GetBufferCount()
        {
            lock (_lockObject)
            {
                return _buffer.Count;
            }
        }

        public List<PriceRecord> GetTodayRecords(string coinType)
        {
            var today = DateTime.Today;
            var records = new List<PriceRecord>();

            string folderPath = Path.Combine(_baseDataPath,
                today.Year.ToString(),
                today.Month.ToString("D2"));

            string fileName = $"{coinType}_{today.Year}{today.Month:D2}.csv";
            string filePath = Path.Combine(folderPath, fileName);

            if (File.Exists(filePath))
            {
                try
                {
                    var lines = File.ReadAllLines(filePath, Encoding.UTF8).Skip(1); // 跳过表头
                    foreach (var line in lines)
                    {
                        var parts = line.Split(',');
                        if (parts.Length >= 7)
                        {
                            var record = new PriceRecord
                            {
                                Timestamp = DateTime.Parse(parts[0]),
                                CoinType = coinType,
                                Price = string.IsNullOrEmpty(parts[3]) ? 0 : double.Parse(parts[3], CultureInfo.InvariantCulture),
                                High24h = string.IsNullOrEmpty(parts[4]) ? 0 : double.Parse(parts[4], CultureInfo.InvariantCulture),
                                Low24h = string.IsNullOrEmpty(parts[5]) ? 0 : double.Parse(parts[5], CultureInfo.InvariantCulture),
                                Change24h = string.IsNullOrEmpty(parts[6]) ? 0 : double.Parse(parts[6], CultureInfo.InvariantCulture)
                            };

                            if (record.Timestamp.Date == today)
                            {
                                records.Add(record);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"读取数据失败: {ex.Message}");
                }
            }

            return records;
        }

        public Dictionary<string, List<PriceRecord>> GetMonthRecords(int year, int month)
        {
            var result = new Dictionary<string, List<PriceRecord>>();
            string[] coinTypes = { "BTC", "ETH" };

            foreach (var coinType in coinTypes)
            {
                var records = new List<PriceRecord>();
                string folderPath = Path.Combine(_baseDataPath, year.ToString(), month.ToString("D2"));
                string fileName = $"{coinType}_{year}{month:D2}.csv";
                string filePath = Path.Combine(folderPath, fileName);

                if (File.Exists(filePath))
                {
                    try
                    {
                        var lines = File.ReadAllLines(filePath, Encoding.UTF8).Skip(1);
                        foreach (var line in lines)
                        {
                            var parts = line.Split(',');
                            if (parts.Length >= 7)
                            {
                                var record = new PriceRecord
                                {
                                    Timestamp = DateTime.Parse(parts[0]),
                                    CoinType = coinType,
                                    Price = string.IsNullOrEmpty(parts[3]) ? 0 : double.Parse(parts[3], CultureInfo.InvariantCulture),
                                    High24h = string.IsNullOrEmpty(parts[4]) ? 0 : double.Parse(parts[4], CultureInfo.InvariantCulture),
                                    Low24h = string.IsNullOrEmpty(parts[5]) ? 0 : double.Parse(parts[5], CultureInfo.InvariantCulture),
                                    Change24h = string.IsNullOrEmpty(parts[6]) ? 0 : double.Parse(parts[6], CultureInfo.InvariantCulture)
                                };
                                records.Add(record);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"读取数据失败: {ex.Message}");
                    }
                }

                result[coinType] = records;
            }

            return result;
        }

        public List<string> GetAvailableMonths()
        {
            var months = new List<string>();

            if (!Directory.Exists(_baseDataPath)) return months;

            // 获取所有年份文件夹
            var yearDirs = Directory.GetDirectories(_baseDataPath);
            foreach (var yearDir in yearDirs)
            {
                string year = Path.GetFileName(yearDir);

                // 获取该年份下的所有月份文件夹
                var monthDirs = Directory.GetDirectories(yearDir);
                foreach (var monthDir in monthDirs)
                {
                    string month = Path.GetFileName(monthDir);
                    months.Add($"{year}/{month}");
                }
            }

            months.Sort();
            return months;
        }
    }

    public class PriceRecord
    {
        public DateTime Timestamp { get; set; }
        public string CoinType { get; set; }
        public double? Price { get; set; }
        public double? High24h { get; set; }
        public double? Low24h { get; set; }
        public double? Change24h { get; set; }
    }
}