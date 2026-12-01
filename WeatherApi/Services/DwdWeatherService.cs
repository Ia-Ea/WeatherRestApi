using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using WeatherApi.Models;
using WeatherApi.Data;


namespace WeatherApi.Services
{
    public class DwdWeatherService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _memoryCache;
        private readonly DBWeather _dbContext;
        
        public DwdWeatherService(IHttpClientFactory httpClientFactory, IMemoryCache memoryCache, DBWeather dbContext)
        {
            _httpClientFactory = httpClientFactory;
            _memoryCache = memoryCache;
            _dbContext = dbContext;
        }


    /// <summary>
    /// Holt Wetterdaten für die angegebenen Koordinaten und Zeitbereich.
        public async Task<WeatherData> ResponseParsen(
            double savedLat,
            double savedLon,
            DateTimeOffset requestStartTime,
            DateTimeOffset requestEndTime,
            CancellationToken cancellationToken)
        {
            WeatherData weatherData = new ()
                {
                    Temperatur = (await GetCachedDataAsync("Temperatur", savedLat, savedLon, cancellationToken)).Values,
                    Windgeschwindigkeit = (await GetCachedDataAsync("Windgeschindigkeit", savedLat, savedLon, cancellationToken)).Values,
                    Niederschlag = (await GetCachedDataAsync("Niederschlag", savedLat, savedLon, cancellationToken)).Values,
                    MessZeitpunkt = requestEndTime
                };
            return weatherData;
        }


    /// <summary>
    /// Holt die Wetterdaten aus dem Cache oder von der DWD-API, wenn sie
        public async Task<CachedWeatherData> GetCachedDataAsync(
            string catagorie,
            double lat,
            double lon,
            CancellationToken cancellationToken)
        {
            string nearestStationId = await _dbContext.GetNeartStationIdAsync(
                lat,
                lon,
                catagorie,
                cancellationToken);

            string cacheKey = $"{catagorie}_station_{nearestStationId}";


            if (_memoryCache.TryGetValue(cacheKey, out CachedWeatherData? cachedData))
            {
                return cachedData! ;
            }

            CachedWeatherData? freshData = await GetDataFromDwdAsync(
                nearestStationId,
                catagorie,
                cancellationToken);

            // var cacheEntryOptions = new MemoryCacheEntryOptions()
            //    .SetAbsoluteExpiration(TimeSpan.FromMinutes(15));

            _memoryCache.Set(cacheKey, freshData);
            DwdBackgroundWorker.ActiveCacheKeys.TryAdd(cacheKey, true);

            return freshData;
        }


    /// <summary>
    /// 
        public void InvalidateCache()
        {
            _memoryCache.Remove("CurrentWeatherData");
        }


    /// <summary>
    /// Ruft Wetterdaten von der DWD-API ab und speichert sie im Cache
        public async Task<CachedWeatherData> GetDataFromDwdAsync(
            string nearstStationId,
            string catagorie,
            CancellationToken cancellationToken)
        {
            string tempZipUrl = $"https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/air_temperature/now/10minutenwerte_TU_{nearstStationId}_now.zip";
            string windZipUrl = $"https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/wind/now/10minutenwerte_wind_{nearstStationId}_now.zip";
            string precipZipUrl = $"https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/precipitation/now/10minutenwerte_nieder_{nearstStationId}_now.zip";

            CachedWeatherData cachedWeatherData = new();
            
            try
            {
                if (string.IsNullOrEmpty(nearstStationId))
                    return cachedWeatherData;

                string zipUrl = string.Empty;
                int PartsCount = 0;

                if (catagorie == "Temperatur")
                {
                    zipUrl = tempZipUrl;
                    PartsCount = 9;
                }
                else if(catagorie == "Windgeschindigkeit")
                {
                    zipUrl = windZipUrl;
                    PartsCount = 6;
                }
                else if(catagorie == "Niederschlag")
                {
                    zipUrl = precipZipUrl;
                    PartsCount = 7;
                }

                cachedWeatherData = await ParseLastMeasureAsync(
                    zipUrl,
                    catagorie,
                    PartsCount,
                    cachedWeatherData,
                    cancellationToken);
            }
            catch(Exception ex)
            {
                Console.WriteLine(ex);
            }

            return cachedWeatherData;
        } 

    
    /// <summary>
    /// Holt den letzten Messwert aus der DWD-API und speichert ihn in cachedWeatherData
        private async Task<CachedWeatherData> ParseLastMeasureAsync(
            string zipUrl,
            string catagorie,
            int PartsCount,
            CachedWeatherData cachedWeatherData,
            CancellationToken cancellationToken)
        {
            HttpClient client = _httpClientFactory.CreateClient();
                // Einige Server verlangen einen User-Agent, sonst blockieren sie den Download
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Compatible; C# Weather Client)");

            byte[]? zipBytes = null; 
            try
            {
                zipBytes = await client.GetByteArrayAsync(zipUrl, cancellationToken);
            }
            catch(HttpRequestException ex)
            {
                Console.WriteLine($"Fehler beim herunterladen der {catagorie}-ZipDatei{ex.Message}"); 
                return cachedWeatherData;  
            }

            using MemoryStream memoryStream = new (zipBytes);
            using ZipArchive archive = new (memoryStream, ZipArchiveMode.Read);
            ZipArchiveEntry? dataEntry = archive.Entries.FirstOrDefault(e => e.Name.StartsWith("produkt_", StringComparison.OrdinalIgnoreCase));
            
            if (dataEntry == null)
                return cachedWeatherData; 

            using Stream stream = dataEntry.Open();
            using StreamReader reader = new (stream);
            
            return cachedWeatherData = await ZipFileParsen(reader, PartsCount, catagorie, cachedWeatherData);
        }


    /// <summary>
    /// Parst die Wetterdaten aus dem StreamReader und speichert sie in cachedWeatherData
        public async Task<CachedWeatherData> ZipFileParsen(StreamReader reader, int PartsCount, string catagorie, CachedWeatherData cachedWeatherData)
        {
             string? line;
            bool isHeader = true;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                if (isHeader) 
                { 
                    isHeader = false; 
                    continue; // Die erste Zeile ist die Spaltenüberschrift -> überspringen
                }
                
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                string[] parts = line.Split(';');
                if (parts.Length < PartsCount) 
                    continue;

                string dateStr = parts[1].Trim(); // Spalte MESS_DATUM (z.B. "202504040000")
                string searchedPart = string.Empty;
                
                if (DateTime.TryParseExact(dateStr, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime messTime))
                {
                    if(catagorie == "Temperatur" || catagorie == "Niederschlag")
                        searchedPart = parts[4];
                    
                    else if(catagorie == "Windgeschindigkeit")
                        searchedPart = parts[3];

                    if (double.TryParse(searchedPart, NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                    {
                        if (val != -999)
                        {
                            cachedWeatherData.Values = val;
                            cachedWeatherData.MeasurementTimestamp = messTime;
                        }
                    }
                }
            }
            return cachedWeatherData;
        }
    }

    /// <summary>
    /// Repräsentiert die zwischengespeicherten Wetterdaten.
    public class CachedWeatherData
    {
        public DateTime MeasurementTimestamp { get; set; }
        public double Values { get; set; } = new double();
    }
}
