using Microsoft.EntityFrameworkCore;

namespace WeatherApi.Data
{
    public class DBWeather : DbContext
    {
        public DBWeather(DbContextOptions<DBWeather> options) : base(options)
        {
        
        }
    
    
    /// Repräsentiert die DWD-Stationen in der Datenbank.
        public DbSet<DwdStation> DwdStations { get; set; } = null!;


    /// Konfiguriert die Modellbeziehungen und -eigenschaften.
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DwdStation>()
                .HasKey(station => station.id);

            modelBuilder.Entity<DwdStation>()
                .HasIndex(station => new { station.stationid, station.stationtype })
                .IsUnique();
        }


    /// Holt die ID der nächstgelegenen Station basierend auf den gegebenen Koordinaten.
        public async Task<string> GetNeartStationIdAsync(
            double lat,
            double lon,
            string category,
            CancellationToken cancellationToken)
        {
            DwdStation? nearestStation = await DwdStations
                .Where(station => station.stationtype == category)
                .OrderBy(s => Math.Pow(s.latitude - lat, 2) + Math.Pow(s.longitude - lon, 2))
                .ThenBy(s => s.stationid)
                .FirstOrDefaultAsync(cancellationToken);

            return nearestStation?.stationid ?? string.Empty;
        }


    /// Fügt eine neue Station hinzu.
        public async Task<DwdStation> AddStationAsync(DwdStation station, CancellationToken cancellationToken)
        {
            await DwdStations.AddAsync(station, cancellationToken);
            await SaveChangesAsync(cancellationToken);
            return station;
        }


    /// Holt alle Stationen.
        public Task<List<DwdStation>> GetAllStationsAsync(CancellationToken cancellationToken)
        {
            return DwdStations.AsNoTracking().ToListAsync(cancellationToken);
        }


    /// Holt eine Station anhand ihrer internen Datenbank-ID.
        public Task<DwdStation?> GetStationByIdAsync(long id, CancellationToken cancellationToken)
        {
            return DwdStations.AsNoTracking().FirstOrDefaultAsync(station => station.id == id, cancellationToken);
        }

    
    /// Überprüft, ob eine Station mit der angegebenen DWD-Station-ID und Kategorie bereits existiert, 
    /// Um Duplicate-Einträge zu vermeiden.
        public Task<bool> StationIdentityExistsAsync(
            string stationId,
            string stationType,
            CancellationToken cancellationToken,
            long? excludingId = null)
        {
            return DwdStations.AnyAsync(
                station => station.stationid == stationId
                    && station.stationtype == stationType
                    && (!excludingId.HasValue || station.id != excludingId.Value),
                cancellationToken);
        }


    /// Aktualisiert eine bestehende Station.
        public async Task<bool> UpdateStationAsync(
            long id,
            DwdStation updatedStation,
            CancellationToken cancellationToken)
        {
            DwdStation? existingStation = await DwdStations
                .FirstOrDefaultAsync(station => station.id == id, cancellationToken);

            if (existingStation is null)
                return false;

            existingStation.stationid = updatedStation.stationid;
            existingStation.name = updatedStation.name;
            existingStation.latitude = updatedStation.latitude;
            existingStation.longitude = updatedStation.longitude;
            existingStation.stationtype = updatedStation.stationtype;

            await SaveChangesAsync(cancellationToken);
            return true;
        }


    /// Löscht eine Station anhand ihrer internen Datenbank-ID.
        public async Task<bool> DeleteStationAsync(long id, CancellationToken cancellationToken)
        {
            DwdStation? station = await DwdStations
                .FirstOrDefaultAsync(item => item.id == id, cancellationToken);

            if (station is null)
                return false;

            DwdStations.Remove(station);
            await SaveChangesAsync(cancellationToken);
            return true;
        }


    /// Fügt neue Stationen hinzu oder aktualisiert bestehende basierend auf der DWD
        public async Task UpsertStationsAsync(
            IEnumerable<DwdStation> stations,
            CancellationToken cancellationToken)
        {
            List<DwdStation> importedStations = stations.ToList();
            if (importedStations.Count == 0)
                return;

            string[] stationTypes = importedStations
                .Select(station => station.stationtype)
                .Distinct()
                .ToArray();

            List<DwdStation> existingStations = await DwdStations
                .Where(station => stationTypes.Contains(station.stationtype))
                .ToListAsync(cancellationToken);

            Dictionary<(string StationId, string StationType), DwdStation> existingByKey = existingStations
                .GroupBy(station => (station.stationid, station.stationtype))
                .ToDictionary(group => group.Key, group => group.First());

            foreach (DwdStation importedStation in importedStations)
            {
                var key = (importedStation.stationid, importedStation.stationtype);
                if (existingByKey.TryGetValue(key, out DwdStation? existingStation))
                {
                    existingStation.name = importedStation.name;
                    existingStation.latitude = importedStation.latitude;
                    existingStation.longitude = importedStation.longitude;
                    continue;
                }

                await DwdStations.AddAsync(importedStation, cancellationToken);
                existingByKey.Add(key, importedStation);
            }

            await SaveChangesAsync(cancellationToken);
        }
    }
}

