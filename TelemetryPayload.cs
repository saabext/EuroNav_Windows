using System.Text.Json.Serialization;

namespace EuroNav.WindowsBridge;

public sealed class TelemetryFrameDto
{
    [JsonPropertyName("timestamp")] public long Timestamp { get; set; }
    [JsonPropertyName("source")] public string Source { get; set; } = "lan-websocket";
    [JsonPropertyName("gamePaused")] public bool GamePaused { get; set; }
    [JsonPropertyName("truck")] public TruckDto Truck { get; set; } = new();
    [JsonPropertyName("job")] public JobDto Job { get; set; } = new();
    [JsonPropertyName("driver")] public DriverDto Driver { get; set; } = new();
    [JsonPropertyName("navigation")] public NavigationDto Navigation { get; set; } = new();
}

public sealed class TruckDto
{
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("z")] public double Z { get; set; }
    [JsonPropertyName("heading")] public double Heading { get; set; }
    [JsonPropertyName("speedKmh")] public double SpeedKmh { get; set; }
    [JsonPropertyName("speedLimitKmh")] public double SpeedLimitKmh { get; set; }
    [JsonPropertyName("rpm")] public double Rpm { get; set; }
    [JsonPropertyName("maxRpm")] public double MaxRpm { get; set; } = 2500;
    [JsonPropertyName("gear")] public int Gear { get; set; }
    [JsonPropertyName("cruiseControlKmh")] public double CruiseControlKmh { get; set; }
    [JsonPropertyName("fuelLiters")] public double FuelLiters { get; set; }
    [JsonPropertyName("fuelCapacityLiters")] public double FuelCapacityLiters { get; set; } = 800;
    [JsonPropertyName("fuelAvgConsumptionLPer100Km")] public double FuelAvgConsumptionLPer100Km { get; set; } = 32;
    [JsonPropertyName("adblueLiters")] public double AdblueLiters { get; set; }
    [JsonPropertyName("adblueCapacityLiters")] public double AdblueCapacityLiters { get; set; } = 90;
    [JsonPropertyName("airPressurePsi")] public double AirPressurePsi { get; set; }
    [JsonPropertyName("oilTempC")] public double OilTempC { get; set; }
    [JsonPropertyName("oilPressurePsi")] public double OilPressurePsi { get; set; }
    [JsonPropertyName("waterTempC")] public double WaterTempC { get; set; }
    [JsonPropertyName("batteryVoltage")] public double BatteryVoltage { get; set; } = 28.0;
    [JsonPropertyName("odometerKm")] public double OdometerKm { get; set; }
    [JsonPropertyName("retarderLevel")] public int RetarderLevel { get; set; }
    [JsonPropertyName("parkingBrake")] public bool ParkingBrake { get; set; }
    [JsonPropertyName("engineBrake")] public bool EngineBrake { get; set; }
    [JsonPropertyName("blinkerLeft")] public bool BlinkerLeft { get; set; }
    [JsonPropertyName("blinkerRight")] public bool BlinkerRight { get; set; }
    [JsonPropertyName("lightsLowBeam")] public bool LightsLowBeam { get; set; } = true;
    [JsonPropertyName("lightsHighBeam")] public bool LightsHighBeam { get; set; }
    [JsonPropertyName("lightsHazard")] public bool LightsHazard { get; set; }
    [JsonPropertyName("brand")] public string Brand { get; set; } = "Scania";
    [JsonPropertyName("model")] public string Model { get; set; } = "S730";
    [JsonPropertyName("wear")] public WearDto Wear { get; set; } = new();
}

public sealed class WearDto
{
    [JsonPropertyName("engine")] public double Engine { get; set; }
    [JsonPropertyName("transmission")] public double Transmission { get; set; }
    [JsonPropertyName("cabin")] public double Cabin { get; set; }
    [JsonPropertyName("chassis")] public double Chassis { get; set; }
    [JsonPropertyName("wheels")] public double Wheels { get; set; }
}

public sealed class JobDto
{
    [JsonPropertyName("active")] public bool Active { get; set; }
    [JsonPropertyName("cargoName")] public string CargoName { get; set; } = string.Empty;
    [JsonPropertyName("cargoMassTonnes")] public double CargoMassTonnes { get; set; }
    [JsonPropertyName("sourceCity")] public string SourceCity { get; set; } = string.Empty;
    [JsonPropertyName("sourceCompany")] public string SourceCompany { get; set; } = string.Empty;
    [JsonPropertyName("destinationCity")] public string DestinationCity { get; set; } = string.Empty;
    [JsonPropertyName("destinationCompany")] public string DestinationCompany { get; set; } = string.Empty;
    [JsonPropertyName("incomeEur")] public long IncomeEur { get; set; }
    [JsonPropertyName("remainingDeliveryMinutes")] public double RemainingDeliveryMinutes { get; set; }
    [JsonPropertyName("cargoDamage")] public double CargoDamage { get; set; }
}

public sealed class DriverDto
{
    [JsonPropertyName("nextRestStopMinutes")] public double NextRestStopMinutes { get; set; }
    [JsonPropertyName("gameTimeLabel")] public string GameTimeLabel { get; set; } = "12:00";
    [JsonPropertyName("gameDay")] public string GameDay { get; set; } = "Mon";
}

public sealed class NavigationDto
{
    [JsonPropertyName("distanceRemainingMeters")] public double DistanceRemainingMeters { get; set; }
    [JsonPropertyName("timeRemainingSeconds")] public double TimeRemainingSeconds { get; set; }
}
