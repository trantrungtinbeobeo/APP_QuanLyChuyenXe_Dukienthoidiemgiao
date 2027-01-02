using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Models.Entities;

namespace quanlychuyenxe_nhom3.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<District> Districts => Set<District>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripAssignment> TripAssignments => Set<TripAssignment>();
    public DbSet<ShipmentOrder> ShipmentOrders => Set<ShipmentOrder>();
    public DbSet<SimulationConfig> SimulationConfigs => Set<SimulationConfig>();
    public DbSet<CongestionZone> CongestionZones => Set<CongestionZone>();
    public DbSet<TollStation> TollStations => Set<TollStation>();
    public DbSet<TollFeeRate> TollFeeRates => Set<TollFeeRate>();
    public DbSet<TollRecord> TollRecords => Set<TollRecord>();
    public DbSet<FuelPriceConfig> FuelPriceConfigs => Set<FuelPriceConfig>();
    public DbSet<FuelExpense> FuelExpenses => Set<FuelExpense>();
    public DbSet<TrafficPeakRule> TrafficPeakRules => Set<TrafficPeakRule>();
    public DbSet<RouteTemplate> RouteTemplates => Set<RouteTemplate>();
    public DbSet<TripGpsLog> TripGpsLogs => Set<TripGpsLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<District>(entity =>
        {
            entity.ToTable("districts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).IsRequired().HasMaxLength(20);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Name).IsRequired().HasMaxLength(100);
            entity.Property(x => x.City).IsRequired().HasMaxLength(100);
            entity.Property(x => x.DirectionZone).IsRequired().HasMaxLength(50);
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.ToTable("vehicles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.LicensePlate).IsRequired().HasMaxLength(20);
            entity.HasIndex(x => x.LicensePlate).IsUnique();
            entity.Property(x => x.VehicleType).IsRequired().HasMaxLength(100);
            entity.Property(x => x.PayloadCapacityTons).HasPrecision(10, 2);
            entity.Property(x => x.FuelNormPer100Km).HasPrecision(8, 2);
        });

        modelBuilder.Entity<Driver>(entity =>
        {
            entity.ToTable("drivers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FullName).IsRequired().HasMaxLength(120);
            entity.Property(x => x.Phone).IsRequired().HasMaxLength(20);
            entity.Property(x => x.LicenseNumber).IsRequired().HasMaxLength(30);
            entity.HasIndex(x => x.LicenseNumber).IsUnique();
        });

        modelBuilder.Entity<Trip>(entity =>
        {
            entity.ToTable("trips");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TripCode).IsRequired().HasMaxLength(32);
            entity.HasIndex(x => x.TripCode).IsUnique();
            entity.Property(x => x.OriginAddress).IsRequired().HasMaxLength(250);
            entity.Property(x => x.DestinationAddress).IsRequired().HasMaxLength(250);
            entity.Property(x => x.SelectedRouteName).HasMaxLength(200);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.Property(x => x.PlannedDistanceKm).HasPrecision(10, 2);
            entity.Property(x => x.ActualDistanceKm).HasPrecision(10, 2);
            entity.Property(x => x.CongestionFactor).HasPrecision(5, 2);

            entity.Property(x => x.CachedPolylineJson).HasColumnType("text");
            entity.Property(x => x.RouteProvider).HasMaxLength(32);
            entity.Property(x => x.TrafficAdvisoryMessage).HasMaxLength(200);

            entity.HasOne(x => x.PrimaryDistrict)
                .WithMany()
                .HasForeignKey(x => x.PrimaryDistrictId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TripAssignment>(entity =>
        {
            entity.ToTable("trip_assignments");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TripId, x.IsActive });

            entity.HasOne<Trip>()
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Vehicle>()
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Driver>()
                .WithMany()
                .HasForeignKey(x => x.DriverId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShipmentOrder>(entity =>
        {
            entity.ToTable("shipment_orders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OrderCode).IsRequired().HasMaxLength(32);
            entity.HasIndex(x => x.OrderCode).IsUnique();
            entity.Property(x => x.WardCode).HasMaxLength(20);
            entity.Property(x => x.CustomerName).IsRequired().HasMaxLength(150);
            entity.Property(x => x.CustomerPhone).IsRequired().HasMaxLength(20);
            entity.Property(x => x.DeliveryAddress).IsRequired().HasMaxLength(250);
            entity.Property(x => x.CargoDescription).IsRequired().HasMaxLength(200);
            entity.Property(x => x.CargoWeightKg).HasPrecision(10, 2);

            entity.HasIndex(x => new { x.DistrictId, x.Status });
            entity.HasIndex(x => new { x.TripId, x.StopSequence });

            entity.HasOne(x => x.District)
                .WithMany()
                .HasForeignKey(x => x.DistrictId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Trip)
                .WithMany(t => t.Orders)
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SimulationConfig>(entity =>
        {
            entity.ToTable("simulation_configs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PeakHourSpeedMultiplier).HasPrecision(5, 2);
            entity.Property(x => x.UpdatedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<CongestionZone>(entity =>
        {
            entity.ToTable("congestion_zones");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).IsRequired().HasMaxLength(32);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Name).IsRequired().HasMaxLength(150);
            entity.Property(x => x.Description).HasMaxLength(300);

            entity.HasOne(x => x.District)
                .WithMany()
                .HasForeignKey(x => x.DistrictId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TollStation>(entity =>
        {
            entity.ToTable("toll_stations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(150);
            entity.Property(x => x.RouteName).IsRequired().HasMaxLength(200);
        });

        modelBuilder.Entity<TollFeeRate>(entity =>
        {
            entity.ToTable("toll_fee_rates");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FeeAmountVnd).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.TollStationId, x.BotVehicleGroup, x.EffectiveFrom }).IsUnique();

            entity.HasOne<TollStation>()
                .WithMany()
                .HasForeignKey(x => x.TollStationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TollRecord>(entity =>
        {
            entity.ToTable("toll_records");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FeeAmountVnd).HasPrecision(18, 2);
            entity.HasIndex(x => x.ClientEventId).IsUnique();

            entity.HasOne<Trip>()
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Vehicle>()
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<TollStation>()
                .WithMany()
                .HasForeignKey(x => x.TollStationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FuelPriceConfig>(entity =>
        {
            entity.ToTable("fuel_price_configs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PricePerLiterVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<FuelExpense>(entity =>
        {
            entity.ToTable("fuel_expenses");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TripId).IsUnique();
            entity.Property(x => x.PlannedDistanceKm).HasPrecision(10, 2);
            entity.Property(x => x.ActualDistanceKm).HasPrecision(10, 2);
            entity.Property(x => x.FuelNormPer100Km).HasPrecision(8, 2);
            entity.Property(x => x.UnitFuelPriceVnd).HasPrecision(18, 2);
            entity.Property(x => x.EstimatedFuelCostVnd).HasPrecision(18, 2);
            entity.Property(x => x.ActualFuelCostVnd).HasPrecision(18, 2);
            entity.Property(x => x.ExtraCostVnd).HasPrecision(18, 2);
            entity.Property(x => x.ExtraCostNote).HasMaxLength(300);

            entity.HasOne<Trip>()
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<Vehicle>()
                .WithMany()
                .HasForeignKey(x => x.VehicleId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TrafficPeakRule>(entity =>
        {
            entity.ToTable("traffic_peak_rules");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(300);
            entity.Property(x => x.CongestionMultiplier).HasPrecision(5, 2);
        });

        modelBuilder.Entity<RouteTemplate>(entity =>
        {
            entity.ToTable("route_templates");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RouteName).IsRequired().HasMaxLength(200);
            entity.Property(x => x.OriginArea).IsRequired().HasMaxLength(100);
            entity.Property(x => x.DestinationArea).IsRequired().HasMaxLength(100);
            entity.Property(x => x.DistanceKm).HasPrecision(10, 2);
        });

        modelBuilder.Entity<TripGpsLog>(entity =>
        {
            entity.ToTable("trip_gps_logs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ClientLogId)
                .IsRequired()
                .HasMaxLength(64);

            entity.Property(x => x.SignalState)
                .IsRequired()
                .HasMaxLength(32)
                .HasDefaultValue("OK");

            entity.HasIndex(x => x.ClientLogId)
                .IsUnique()
                .HasDatabaseName("ux_trip_gps_logs_client_log_id");

            entity.HasIndex(x => new { x.TripId, x.RecordedAtUtc })
                .HasDatabaseName("ix_trip_gps_logs_trip_id_recorded_at_utc");

            entity.HasOne(x => x.Trip)
                .WithMany()
                .HasForeignKey(x => x.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
