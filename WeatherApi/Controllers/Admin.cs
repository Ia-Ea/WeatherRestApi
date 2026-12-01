using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeatherApi.Data;

namespace WeatherApi.Controllers;

[ApiController]
[Route("api/admin")]
public class AdminController : ControllerBase
{
    private readonly DBWeather _context;
    private readonly IHttpClientFactory _httpClientFactory;

    public AdminController(DBWeather context, IHttpClientFactory httpClientFactory)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
    }
    

    [HttpGet("import-stations")]
    public async Task<IActionResult> TriggerStationImport(CancellationToken cancellationToken)
    {
        try
        {
            List<DwdStation> stationList = new List<DwdStation>();
            string url = "";
            List<string> catgories = ["Temperatur", "Windgeschindigkeit", "Niederschlag" ];
            foreach(string catagorie in catgories)
            {
                if(catagorie == "Temperatur")
                {
                    url = "https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/air_temperature/now/zehn_now_tu_Beschreibung_Stationen.txt";
                    stationList = await GetDwdStationListAsync(url, cancellationToken);
                    
                    if (stationList.Count > 0) 
                    {
                        foreach(DwdStation station in stationList)
                            {station.stationtype = "Temperatur";}
                        await _context.UpsertStationsAsync(stationList, cancellationToken);
                        Console.WriteLine($"{stationList.Count} neue TemeraturStationen erfolgreich importiert!");
                    }
                }
                if(catagorie == "Windgeschindigkeit")
                {
                    url = "https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/wind/now/zehn_now_ff_Beschreibung_Stationen.txt";
                    stationList = await GetDwdStationListAsync(url, cancellationToken);
                    foreach(DwdStation station in stationList)
                        {station.stationtype = "Windgeschindigkeit";}
                    if (stationList.Count > 0)
                    {
                        await _context.UpsertStationsAsync(stationList, cancellationToken);
                        Console.WriteLine($"{stationList.Count} neue WindStationen erfolgreich importiert!");
                    }
                }
                if(catagorie == "Niederschlag")
                {
                    url = "https://opendata.dwd.de/climate_environment/CDC/observations_germany/climate/10_minutes/precipitation/now/zehn_now_rr_Beschreibung_Stationen.txt";
                    stationList = await GetDwdStationListAsync(url, cancellationToken);
                    foreach(DwdStation station in stationList)
                        {station.stationtype = "Niederschlag";}
                    if (stationList.Count > 0)
                    {
                        await _context.UpsertStationsAsync(stationList, cancellationToken);
                        Console.WriteLine($"{stationList.Count} neue NiederschlagStationen erfolgreich importiert!");
                    }
                }
            }
            return Ok(new { Message = "Alle Stationen sind in der DB geschreiben" });
        }
        catch (Exception ex)
        {   
            string? innerMessage = ex.InnerException?.Message;
            Console.WriteLine("--- ECHTER DB-FEHLER ---");
            Console.WriteLine(innerMessage);
    
            return StatusCode(500, new { Error = innerMessage });
        }
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="url"></param>
    /// <returns></returns>
    public async Task<List<DwdStation>> GetDwdStationListAsync(string url, CancellationToken cancellationToken)
    {
        List<DwdStation> stationList = new List<DwdStation>();
        HttpClient client = _httpClientFactory.CreateClient();

        try
        {
            string? fileContent = await client.GetStringAsync(url, cancellationToken);
            using StringReader reader = new StringReader(fileContent);
            string[] lines = fileContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            // DWD-Header überspringen (die ersten Zeilen sind Beschreibung)
            bool dataStarted = false;
            string? line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                if (line.Contains("---"))
                {
                    dataStarted = true;
                    continue;
                }

                if (!dataStarted)
                    continue;
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                await LineParsen(line, stationList);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"HTTP-Fehler beim Abrufen der Stationen von {url}: {ex.Message}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Allgemeiner Fehler beim Abrufen der Stationen von {url}: {ex.Message}");
        }
        finally
        {
            client.Dispose();
        }
        return stationList;
    }

    /// <summary>
    /// 
    /// </summary>
    /// <returns></returns>
    [HttpDelete("clear-stations")]
    public async Task<IActionResult> ClearStations(CancellationToken cancellationToken)
    {
        try
        {
            List<DwdStation> stations = await _context.DwdStations.ToListAsync(cancellationToken);
            _context.DwdStations.RemoveRange(stations);
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { Message = "Alle Stationen wurden erfolgreich gelöscht." });
        }
        catch (Exception ex)
        {
            string? innerMessage = ex.InnerException?.Message;
            Console.WriteLine("--- ECHTER DB-FEHLER ---");
            Console.WriteLine(innerMessage);

            return StatusCode(500, new { Error = innerMessage });
        }
    }

    /// <summary>
    /// Parst eine Zeile und fügt die geparsten Daten zur Stationenliste hinzu.
    /// </summary>
    /// <param name="line"></param>
    /// <param name="stationList"></param>
    /// <returns></returns>
    public async Task LineParsen(string line, List<DwdStation> stationList)
    {
        try
        {
            string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string dwdstationid = parts[0].Trim();
            if (double.TryParse(parts[4], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(parts[5], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double lon))
            {
                // Der Name fängt ab Index 6 an (falls er aus mehreren Wörtern besteht, fügen wir sie zusammen)
                string stationName = string.Join(" ", parts.Skip(6).Take(parts.Length - 7)); // Ohne das "Frei" am Ende, oder einfach alle bis vor den letzten Eintrag
                stationName = parts[6]; // Erstes Wort des Namens (oder wir bauen es sauber zusammen)
                stationList.Add(new DwdStation
                {
                    stationid = dwdstationid,
                    name = stationName,
                    latitude = lat,
                    longitude = lon
                });
            }
        }
        catch(HttpRequestException ex)
        {
            Console.WriteLine(ex);
        }
        catch(Exception ex)
        {
            Console.WriteLine(ex);
        }
    }
}