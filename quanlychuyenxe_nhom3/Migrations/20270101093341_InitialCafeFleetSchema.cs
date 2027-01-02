using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace quanlychuyenxe_nhom3.Migrations;

/// <inheritdoc />
public partial class _20270101093341_InitialCafeFleetSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "districts",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                DirectionZone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                CenterLat = table.Column<double>(type: "double precision", nullable: false),
                CenterLng = table.Column<double>(type: "double precision", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_districts", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "drivers",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FullName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                LicenseNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                LicenseClass = table.Column<int>(type: "integer", nullable: false),
                LicenseExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_drivers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "fuel_price_configs",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FuelType = table.Column<int>(type: "integer", nullable: false),
                PricePerLiterVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_fuel_price_configs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "route_templates",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                RouteName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                OriginArea = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                DestinationArea = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                DistanceKm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                BaseDurationMinutes = table.Column<int>(type: "integer", nullable: false),
                TollStationIds = table.Column<List<int>>(type: "integer[]", nullable: false),
                IsHighway = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_route_templates", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "simulation_configs",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                IsPeakHour = table.Column<bool>(type: "boolean", nullable: false),
                PeakHourSpeedMultiplier = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                DefaultCongestionSpeedKmh = table.Column<double>(type: "double precision", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_simulation_configs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "toll_stations",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                RouteName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Latitude = table.Column<double>(type: "double precision", nullable: false),
                Longitude = table.Column<double>(type: "double precision", nullable: false),
                GeofenceRadiusMeters = table.Column<double>(type: "double precision", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_toll_stations", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "traffic_peak_rules",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                CongestionMultiplier = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_traffic_peak_rules", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "vehicles",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                LicensePlate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                VehicleType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PayloadCapacityTons = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                BotVehicleGroup = table.Column<int>(type: "integer", nullable: false),
                RequiredLicenseClass = table.Column<int>(type: "integer", nullable: false),
                FuelNormPer100Km = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                FuelType = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_vehicles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "congestion_zones",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                DistrictId = table.Column<int>(type: "integer", nullable: true),
                Latitude = table.Column<double>(type: "double precision", nullable: false),
                Longitude = table.Column<double>(type: "double precision", nullable: false),
                RadiusMeters = table.Column<double>(type: "double precision", nullable: false),
                Severity = table.Column<int>(type: "integer", nullable: false),
                CongestionSpeedKmh = table.Column<double>(type: "double precision", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_congestion_zones", x => x.Id);
                table.ForeignKey(
                    name: "FK_congestion_zones_districts_DistrictId",
                    column: x => x.DistrictId,
                    principalTable: "districts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "trips",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TripCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                PrimaryDistrictId = table.Column<int>(type: "integer", nullable: true),
                OriginAddress = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                OriginLat = table.Column<double>(type: "double precision", nullable: false),
                OriginLng = table.Column<double>(type: "double precision", nullable: false),
                DestinationAddress = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                DestinationLat = table.Column<double>(type: "double precision", nullable: false),
                DestinationLng = table.Column<double>(type: "double precision", nullable: false),
                PlannedDepartureTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ActualDepartureTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                EstimatedArrivalTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ActualArrivalTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                PlannedDistanceKm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                ActualDistanceKm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                CongestionFactor = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                EstimatedDurationMinutes = table.Column<int>(type: "integer", nullable: false),
                EtaSource = table.Column<int>(type: "integer", nullable: false),
                SelectedRouteName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                CachedPolylineJson = table.Column<string>(type: "text", nullable: true),
                BaseDistanceMeters = table.Column<double>(type: "double precision", nullable: true),
                BaseDurationSeconds = table.Column<int>(type: "integer", nullable: true),
                RouteProvider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                RouteCachedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                RouteRerouteCount = table.Column<int>(type: "integer", nullable: false),
                SmoothedSpeedKmh = table.Column<double>(type: "double precision", nullable: true),
                LastBroadcastEtaUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastDelayMinutes = table.Column<int>(type: "integer", nullable: false),
                TrafficAdvisoryMessage = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trips", x => x.Id);
                table.ForeignKey(
                    name: "FK_trips_districts_PrimaryDistrictId",
                    column: x => x.PrimaryDistrictId,
                    principalTable: "districts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "toll_fee_rates",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TollStationId = table.Column<int>(type: "integer", nullable: false),
                BotVehicleGroup = table.Column<int>(type: "integer", nullable: false),
                FeeAmountVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_toll_fee_rates", x => x.Id);
                table.ForeignKey(
                    name: "FK_toll_fee_rates_toll_stations_TollStationId",
                    column: x => x.TollStationId,
                    principalTable: "toll_stations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "fuel_expenses",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TripId = table.Column<int>(type: "integer", nullable: false),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                PlannedDistanceKm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                ActualDistanceKm = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                FuelNormPer100Km = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                UnitFuelPriceVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                EstimatedFuelCostVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                ActualFuelCostVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                ExtraCostVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                ExtraCostNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_fuel_expenses", x => x.Id);
                table.ForeignKey(
                    name: "FK_fuel_expenses_trips_TripId",
                    column: x => x.TripId,
                    principalTable: "trips",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_fuel_expenses_vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "shipment_orders",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                OrderCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                TripId = table.Column<int>(type: "integer", nullable: true),
                StopSequence = table.Column<int>(type: "integer", nullable: true),
                DistrictId = table.Column<int>(type: "integer", nullable: false),
                WardCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                CustomerName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                CustomerPhone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                DeliveryAddress = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                DeliveryLat = table.Column<double>(type: "double precision", nullable: false),
                DeliveryLng = table.Column<double>(type: "double precision", nullable: false),
                CargoDescription = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                CargoWeightKg = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                EstimatedArrivalAtStopUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DeliveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_shipment_orders", x => x.Id);
                table.ForeignKey(
                    name: "FK_shipment_orders_districts_DistrictId",
                    column: x => x.DistrictId,
                    principalTable: "districts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_shipment_orders_trips_TripId",
                    column: x => x.TripId,
                    principalTable: "trips",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "toll_records",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TripId = table.Column<int>(type: "integer", nullable: false),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                TollStationId = table.Column<int>(type: "integer", nullable: false),
                PassedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FeeAmountVnd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                DetectionMethod = table.Column<int>(type: "integer", nullable: false),
                ClientEventId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_toll_records", x => x.Id);
                table.ForeignKey(
                    name: "FK_toll_records_toll_stations_TollStationId",
                    column: x => x.TollStationId,
                    principalTable: "toll_stations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_toll_records_trips_TripId",
                    column: x => x.TripId,
                    principalTable: "trips",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_toll_records_vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "trip_assignments",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TripId = table.Column<int>(type: "integer", nullable: false),
                VehicleId = table.Column<int>(type: "integer", nullable: false),
                DriverId = table.Column<int>(type: "integer", nullable: false),
                ShiftStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ShiftEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trip_assignments", x => x.Id);
                table.ForeignKey(
                    name: "FK_trip_assignments_drivers_DriverId",
                    column: x => x.DriverId,
                    principalTable: "drivers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_trip_assignments_trips_TripId",
                    column: x => x.TripId,
                    principalTable: "trips",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_trip_assignments_vehicles_VehicleId",
                    column: x => x.VehicleId,
                    principalTable: "vehicles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "trip_gps_logs",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ClientLogId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TripId = table.Column<int>(type: "integer", nullable: false),
                Latitude = table.Column<double>(type: "double precision", nullable: false),
                Longitude = table.Column<double>(type: "double precision", nullable: false),
                SpeedKmh = table.Column<double>(type: "double precision", nullable: false),
                AccuracyM = table.Column<double>(type: "double precision", nullable: false),
                IsOfflineLog = table.Column<bool>(type: "boolean", nullable: false),
                SignalState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "OK"),
                RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                SyncedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trip_gps_logs", x => x.Id);
                table.ForeignKey(
                    name: "FK_trip_gps_logs_trips_TripId",
                    column: x => x.TripId,
                    principalTable: "trips",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_congestion_zones_Code",
            table: "congestion_zones",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_congestion_zones_DistrictId",
            table: "congestion_zones",
            column: "DistrictId");

        migrationBuilder.CreateIndex(
            name: "IX_districts_Code",
            table: "districts",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_drivers_LicenseNumber",
            table: "drivers",
            column: "LicenseNumber",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_fuel_expenses_TripId",
            table: "fuel_expenses",
            column: "TripId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_fuel_expenses_VehicleId",
            table: "fuel_expenses",
            column: "VehicleId");

        migrationBuilder.CreateIndex(
            name: "IX_shipment_orders_DistrictId_Status",
            table: "shipment_orders",
            columns: new[] { "DistrictId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_shipment_orders_OrderCode",
            table: "shipment_orders",
            column: "OrderCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_shipment_orders_TripId_StopSequence",
            table: "shipment_orders",
            columns: new[] { "TripId", "StopSequence" });

        migrationBuilder.CreateIndex(
            name: "IX_toll_fee_rates_TollStationId_BotVehicleGroup_EffectiveFrom",
            table: "toll_fee_rates",
            columns: new[] { "TollStationId", "BotVehicleGroup", "EffectiveFrom" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_toll_records_ClientEventId",
            table: "toll_records",
            column: "ClientEventId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_toll_records_TollStationId",
            table: "toll_records",
            column: "TollStationId");

        migrationBuilder.CreateIndex(
            name: "IX_toll_records_TripId",
            table: "toll_records",
            column: "TripId");

        migrationBuilder.CreateIndex(
            name: "IX_toll_records_VehicleId",
            table: "toll_records",
            column: "VehicleId");

        migrationBuilder.CreateIndex(
            name: "IX_trip_assignments_DriverId",
            table: "trip_assignments",
            column: "DriverId");

        migrationBuilder.CreateIndex(
            name: "IX_trip_assignments_TripId_IsActive",
            table: "trip_assignments",
            columns: new[] { "TripId", "IsActive" });

        migrationBuilder.CreateIndex(
            name: "IX_trip_assignments_VehicleId",
            table: "trip_assignments",
            column: "VehicleId");

        migrationBuilder.CreateIndex(
            name: "ix_trip_gps_logs_trip_id_recorded_at_utc",
            table: "trip_gps_logs",
            columns: new[] { "TripId", "RecordedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "ux_trip_gps_logs_client_log_id",
            table: "trip_gps_logs",
            column: "ClientLogId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_trips_PrimaryDistrictId",
            table: "trips",
            column: "PrimaryDistrictId");

        migrationBuilder.CreateIndex(
            name: "IX_trips_TripCode",
            table: "trips",
            column: "TripCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_vehicles_LicensePlate",
            table: "vehicles",
            column: "LicensePlate",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "congestion_zones");

        migrationBuilder.DropTable(
            name: "fuel_expenses");

        migrationBuilder.DropTable(
            name: "fuel_price_configs");

        migrationBuilder.DropTable(
            name: "route_templates");

        migrationBuilder.DropTable(
            name: "shipment_orders");

        migrationBuilder.DropTable(
            name: "simulation_configs");

        migrationBuilder.DropTable(
            name: "toll_fee_rates");

        migrationBuilder.DropTable(
            name: "toll_records");

        migrationBuilder.DropTable(
            name: "traffic_peak_rules");

        migrationBuilder.DropTable(
            name: "trip_assignments");

        migrationBuilder.DropTable(
            name: "trip_gps_logs");

        migrationBuilder.DropTable(
            name: "toll_stations");

        migrationBuilder.DropTable(
            name: "drivers");

        migrationBuilder.DropTable(
            name: "vehicles");

        migrationBuilder.DropTable(
            name: "trips");

        migrationBuilder.DropTable(
            name: "districts");
    }
}
