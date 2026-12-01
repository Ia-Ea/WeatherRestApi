using Microsoft.AspNetCore.Mvc;
using Namotion.Reflection;
using WeatherApi.Models;
using WeatherApi.Data;
using WeatherApi.Services;


namespace WeatherApi.Controllers;

[ApiController]
[Route("api/Weather")]
public class WeatherController : ControllerBase
{
    private readonly DwdWeatherService _weatherService;
    private readonly DBWeather _dbWeather;

    public WeatherController(DwdWeatherService weatherService, DBWeather dbWeather)
    {
        _weatherService = weatherService;
        _dbWeather = dbWeather;
    }
    

/// <summary>
/// Holt Wetterdaten für die angegebenen Koordinaten und Zeitbereich.
    [HttpGet("GetWeatherData")]
    public async Task<ActionResult<WeatherData>> GetWeatherDataAsync(
        [FromQuery] double? lat,
        [FromQuery] double? lon,
        [FromQuery] DateTimeOffset? starttime,
        [FromQuery] DateTimeOffset? endtime,
        CancellationToken cancellationToken)
    {
        if (!TimeParameterValidation(starttime, endtime, out DateTimeOffset requestStartTime, out DateTimeOffset requestEndTime))
            return BadRequest("Startzeit darf nicht nach der Endzeit liegen.");

        if (!KordinatoorValidation(lat, lon, out double savedLat, out double savedLon))
            return BadRequest("Ungültige Koordinaten.");

        WeatherData weatherData = await _weatherService.ResponseParsen(
            savedLat,
            savedLon,
            requestStartTime,
            requestEndTime,
            cancellationToken);

        return Ok(weatherData);
    }


/// <summary>
/// Holt eine Liste aller DWD-Stationen.
    [HttpGet("stations")]
    public async Task<ActionResult<List<DwdStation>>> GetDwdStationsAsync(CancellationToken cancellationToken)
    {
        List<DwdStation> stations = await _dbWeather.GetAllStationsAsync(cancellationToken);
        return Ok(stations);
    }


/// <summary>
/// Holt eine Station anhand ihrer internen Datenbank-ID.
    [HttpGet("stations/{id:long}")]
    public async Task<ActionResult<DwdStation>> GetDwdStationByDatabaseId(
        long id,
        CancellationToken cancellationToken)
    {
        if (id <= 0)
        {
            return BadRequest("Ungültige Station ID.");
        }
        DwdStation? station = await _dbWeather.GetStationByIdAsync(id, cancellationToken);
        return station is null ? NotFound() : Ok(station);
    }


/// <summary>
/// Hinzufügen einer neuen DWD-Station.
    [HttpPost("AddDwdStation")]
    public async Task<ActionResult<DwdStation>> AddDwdStationAsync(
        [FromBody] DwdStation station,
        CancellationToken cancellationToken)
    {
        string? validationError = ValidateStation(station);
        if (validationError is not null)
            return BadRequest(validationError);

        if (await _dbWeather.StationIdentityExistsAsync(
                station.stationid,
                station.stationtype,
                cancellationToken))
            return Conflict("Eine Station mit dieser Stations-ID und Kategorie existiert bereits.");

        station.id = 0;
        DwdStation createdStation = await _dbWeather.AddStationAsync(station, cancellationToken);
        return CreatedAtAction(
            nameof(GetDwdStationByDatabaseId),
            new { id = createdStation.id },
            createdStation);
    }


/// <summary>
/// Aktualisiert eine Station anhand ihrer internen Datenbank-ID.
    [HttpPut("stations/{id:long}")]
    public async Task<IActionResult> UpdateDwdStation(
        long id,
        [FromBody] DwdStation station,
        CancellationToken cancellationToken)
    {
        string? validationError = ValidateStation(station);
        if (validationError is not null)
            return BadRequest(validationError);

        if (await _dbWeather.GetStationByIdAsync(id, cancellationToken) is null)
            return NotFound();

        if (await _dbWeather.StationIdentityExistsAsync(
                station.stationid,
                station.stationtype,
                cancellationToken,
                id))
            return Conflict("Eine Station mit dieser Stations-ID und Kategorie existiert bereits.");

        return await _dbWeather.UpdateStationAsync(id, station, cancellationToken)
            ? NoContent()
            : NotFound();
    }


/// <summary>
/// Löscht eine Station anhand ihrer internen Datenbank-ID.
    [HttpDelete("stations/{id:long}")]
    public async Task<IActionResult> DeleteDwdStation(long id, CancellationToken cancellationToken)
    {
        return await _dbWeather.DeleteStationAsync(id, cancellationToken)
            ? NoContent()
            : NotFound();
    }


/// <summary>
/// Validiert die Zeitparameter.
    private bool TimeParameterValidation(
        DateTimeOffset? starttime,
        DateTimeOffset? endtime,
        out DateTimeOffset requestStartTime,
        out DateTimeOffset requestEndTime)
    {
        if (starttime == null && endtime == null)
        {
            requestEndTime = DateTimeOffset.UtcNow;
            requestStartTime = requestEndTime.AddMinutes(-10);
            return true;
        }

        if (starttime == null || endtime == null)
        {
            requestStartTime = default;
            requestEndTime = default;
            return false;
        }

        requestStartTime = starttime.Value;
        requestEndTime = endtime.Value;
        return requestStartTime <= requestEndTime;
    }


/// <summary>
/// Validiert die Koordinaten.
    private bool KordinatoorValidation( double? lat, double? lon, out double savedLat, out double savedLon)
    {
        if (lat == null || lon == null || lat < -90 || lat > 90 || lon < -180 || lon > 180)
        {
            savedLat = 0;
            savedLon = 0;
            return false;
        }
            
        savedLat = lat.Value;
        savedLon = lon.Value;
        return true;
    }

    
/// <summary>
/// Validiert die Station.
    private static string? ValidateStation(DwdStation? station)
    {
        if (station is null)
            return "Station darf nicht null sein.";
        if (string.IsNullOrWhiteSpace(station.stationid)
            || !int.TryParse(station.stationid, out int stationId)
            || stationId <= 0)
            return "Ungültige Stationid.";
        if (string.IsNullOrWhiteSpace(station.name))
            return "Station Name muss angegeben werden.";
        if (!double.IsFinite(station.latitude) || station.latitude < -90 || station.latitude > 90)
            return "Ungültige Latitude.";
        if (!double.IsFinite(station.longitude) || station.longitude < -180 || station.longitude > 180)
            return "Ungültige Longitude.";
        if (station.stationtype is not ("Temperatur" or "Windgeschindigkeit" or "Niederschlag"))
            return "Ungültiger Stationstyp.";

        return null;
    }
}
