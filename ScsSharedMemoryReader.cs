using System.IO.MemoryMappedFiles;
using System.Text;

namespace EuroNav.WindowsBridge;

/// <summary>
/// Reads Euro Truck Simulator 2 telemetry from RenCloud's scs-sdk-plugin v1.12.1
/// shared memory map (Local\SCSTelemetry, 32 KB layout).
/// Offsets verified byte-for-byte against scs-telemetry-common.hpp & SCSSdkConvert.cs (Rev 12).
/// </summary>
public sealed class ScsSharedMemoryReader : IDisposable
{
    private const string SharedMemoryName = @"Local\SCSTelemetry";
    private const int BufferSize = 32 * 1024;
    private const int StringSize = 64;

    // Zone 1 (0..39): Header & timestamps
    private const int OffSdkActive = 0;
    private const int OffPaused = 4;

    // Zone 2 (40..499): Unsigned integers (scs_values, common_ui, config_ui, truck_ui, gameplay_ui)
    private const int OffTimeAbs = 64;                 // common_ui.time_abs (game minutes)
    private const int OffTimeAbsDelivery = 88;         // config_ui.time_abs_delivery (job deadline)
    private const int OffRetarderBrake = 108;          // truck_ui.retarderBrake

    // Zone 3 (500..699): Signed integers (common_i, truck_i, gameplay_i)
    private const int OffRestStop = 500;               // common_i.restStop (minutes)
    private const int OffGearDashboard = 508;          // truck_i.gearDashboard

    // Zone 4 (700..1499): Floats (common_f @ 700, config_f @ 704..947, truck_f @ 948..1455, job_f @ 1468)
    private const int OffFuelCapacity = 704;           // config_f.fuelCapacity
    private const int OffAdblueCapacity = 712;         // config_f.adblueCapacity
    private const int OffEngineRpmMax = 740;           // config_f.engineRpmMax
    private const int OffCargoMass = 748;              // config_f.cargoMass (kg)

    private const int OffSpeed = 948;                  // truck_f.speed (m/s)
    private const int OffEngineRpm = 952;              // truck_f.engineRpm
    private const int OffCruiseControl = 988;          // truck_f.cruiseControlSpeed (m/s)
    private const int OffAirPressure = 992;            // truck_f.airPressure (psi)
    private const int OffFuel = 1000;                  // truck_f.fuel (liters)
    private const int OffFuelAvgConsumption = 1004;    // truck_f.fuelAvgConsumption (liters/km)
    private const int OffFuelRange = 1008;             // truck_f.fuelRange (km)
    private const int OffAdblue = 1012;                // truck_f.adblue (liters)
    private const int OffOilPressure = 1016;           // truck_f.oilPressure (psi)
    private const int OffOilTemp = 1020;               // truck_f.oilTemperature (C)
    private const int OffWaterTemp = 1024;             // truck_f.waterTemperature (C)
    private const int OffBatteryVoltage = 1028;        // truck_f.batteryVoltage (V)
    private const int OffWearEngine = 1036;            // truck_f.wearEngine (0..1)
    private const int OffWearTransmission = 1040;      // truck_f.wearTransmission (0..1)
    private const int OffWearCabin = 1044;             // truck_f.wearCabin (0..1)
    private const int OffWearChassis = 1048;           // truck_f.wearChassis (0..1)
    private const int OffWearWheels = 1052;            // truck_f.wearWheels (0..1)
    private const int OffTruckOdometer = 1056;         // truck_f.truckOdometer (km)
    private const int OffRouteDistance = 1060;         // truck_f.routeDistance (meters)
    private const int OffRouteTime = 1064;             // truck_f.routeTime (seconds)
    private const int OffSpeedLimit = 1068;            // truck_f.speedLimit (m/s)
    private const int OffCargoDamage = 1468;           // job_f.cargoDamage (0..1)

    // Zone 5 (1500..1639): Booleans (config_b @ 1500..1565, truck_b @ 1566..1612)
    private const int OffParkBrake = 1566;             // truck_b.parkBrake
    private const int OffMotorBrake = 1567;            // truck_b.motorBrake
    private const int OffAirPressureWarning = 1568;    // truck_b.airPressureWarning
    private const int OffAirPressureEmergency = 1569;  // truck_b.airPressureEmergency
    private const int OffFuelWarning = 1570;           // truck_b.fuelWarning
    private const int OffAdblueWarning = 1571;         // truck_b.adblueWarning
    private const int OffOilPressureWarning = 1572;    // truck_b.oilPressureWarning
    private const int OffWaterTempWarning = 1573;      // truck_b.waterTemperatureWarning
    private const int OffBatteryVoltageWarning = 1574; // truck_b.batteryVoltageWarning
    private const int OffBlinkerLeftActive = 1578;     // truck_b.blinkerLeftActive
    private const int OffBlinkerRightActive = 1579;    // truck_b.blinkerRightActive
    private const int OffLightsBeamLow = 1583;         // truck_b.lightsBeamLow
    private const int OffLightsBeamHigh = 1584;        // truck_b.lightsBeamHigh
    private const int OffLightsHazard = 1588;          // truck_b.lightsHazard

    // Zone 8 (2200..2299): Double placement (truck_dp)
    private const int OffCoordX = 2200;                // truck_dp.coordinateX
    private const int OffCoordY = 2208;                // truck_dp.coordinateY
    private const int OffCoordZ = 2216;                // truck_dp.coordinateZ
    private const int OffRotationX = 2224;             // truck_dp.rotationX (heading in turns)

    // Zone 9 (2300..3999): Fixed 64-byte UTF-8 strings (config_s)
    private const int OffTruckBrand = 2364;            // config_s.truckBrand[64]
    private const int OffTruckName = 2492;             // config_s.truckName[64]
    private const int OffCargo = 2620;                 // config_s.cargo[64]
    private const int OffCityDst = 2748;               // config_s.cityDst[64]
    private const int OffCompDst = 2876;               // config_s.compDst[64]
    private const int OffCitySrc = 3004;               // config_s.citySrc[64]
    private const int OffCompSrc = 3132;               // config_s.compSrc[64]

    // Zone 10 (4000..4199) & Zone 12 (4300..4399): Job income & special event flags
    private const int OffJobIncome = 4000;             // config_ull.jobIncome (uint64)
    private const int OffOnJob = 4300;                 // special_b.onJob (bool)

    // Zone 14 (6000+): First connected trailer (scsTrailer_t[0], stride 1560 B)
    private const int OffTrailer0Base = 6000;
    private const int OffTrailer0Attached = OffTrailer0Base + 80;     // com_b.attached
    private const int OffTrailer0CargoDamage = OffTrailer0Base + 152; // com_f.cargoDamage
    private const int OffTrailer0WearChassis = OffTrailer0Base + 156; // com_f.wearChassis
    private const int OffTrailer0WearWheels = OffTrailer0Base + 160;  // com_f.wearWheels
    private const int OffTrailer0WearBody = OffTrailer0Base + 164;    // com_f.wearBody

    private readonly byte[] _buffer = new byte[BufferSize];
    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;
    private double _demoAngle;

    public bool TryOpen()
    {
        if (_accessor is not null) return true;
        try
        {
            _mmf = MemoryMappedFile.OpenExisting(SharedMemoryName, MemoryMappedFileRights.Read);
            _accessor = _mmf.CreateViewAccessor(0, BufferSize, MemoryMappedFileAccess.Read);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    public TelemetryFrameDto? ReadFrame(bool demoMode)
    {
        if (demoMode) return CreateDemoFrame();
        if (!TryOpen() || _accessor is null) return null;

        _accessor.ReadArray(0, _buffer, 0, BufferSize);

        // Zone 1: SDK active & paused
        bool sdkActive = _buffer[OffSdkActive] != 0;
        if (!sdkActive) return null;
        bool paused = _buffer[OffPaused] != 0;

        // Zone 2: Unsigned integers
        uint gameMinutes = BitConverter.ToUInt32(_buffer, OffTimeAbs);
        uint deliveryDeadlineMinutes = BitConverter.ToUInt32(_buffer, OffTimeAbsDelivery);
        int retarderLevel = (int)BitConverter.ToUInt32(_buffer, OffRetarderBrake);

        // Zone 3: Signed integers
        int restStopMinutes = BitConverter.ToInt32(_buffer, OffRestStop);
        int displayedGear = BitConverter.ToInt32(_buffer, OffGearDashboard);

        // Zone 4: Configuration & live truck floats
        float fuelCapacity = BitConverter.ToSingle(_buffer, OffFuelCapacity);
        float adblueCapacity = BitConverter.ToSingle(_buffer, OffAdblueCapacity);
        float maxRpm = BitConverter.ToSingle(_buffer, OffEngineRpmMax);
        float cargoMassKg = BitConverter.ToSingle(_buffer, OffCargoMass);

        float speedMs = BitConverter.ToSingle(_buffer, OffSpeed);
        float rpm = BitConverter.ToSingle(_buffer, OffEngineRpm);
        float cruiseControlMs = BitConverter.ToSingle(_buffer, OffCruiseControl);
        float airPressure = BitConverter.ToSingle(_buffer, OffAirPressure);
        float fuelLiters = BitConverter.ToSingle(_buffer, OffFuel);
        float fuelAvgLPerKm = BitConverter.ToSingle(_buffer, OffFuelAvgConsumption);
        float fuelRangeKm = BitConverter.ToSingle(_buffer, OffFuelRange);
        float adblueLiters = BitConverter.ToSingle(_buffer, OffAdblue);
        float oilPressure = BitConverter.ToSingle(_buffer, OffOilPressure);
        float oilTemp = BitConverter.ToSingle(_buffer, OffOilTemp);
        float waterTemp = BitConverter.ToSingle(_buffer, OffWaterTemp);
        float batteryVoltage = BitConverter.ToSingle(_buffer, OffBatteryVoltage);

        float wearEngine = Clamp01(BitConverter.ToSingle(_buffer, OffWearEngine));
        float wearTransmission = Clamp01(BitConverter.ToSingle(_buffer, OffWearTransmission));
        float wearCabin = Clamp01(BitConverter.ToSingle(_buffer, OffWearCabin));
        float wearChassis = Clamp01(BitConverter.ToSingle(_buffer, OffWearChassis));
        float wearWheels = Clamp01(BitConverter.ToSingle(_buffer, OffWearWheels));
        float odometerKm = BitConverter.ToSingle(_buffer, OffTruckOdometer);
        float navDistanceM = BitConverter.ToSingle(_buffer, OffRouteDistance);
        float navTimeS = BitConverter.ToSingle(_buffer, OffRouteTime);
        float speedLimitMs = BitConverter.ToSingle(_buffer, OffSpeedLimit);
        float cargoDamage = Clamp01(BitConverter.ToSingle(_buffer, OffCargoDamage));

        double truckDamagePercent = Math.Round(
            Math.Max(wearEngine, Math.Max(wearTransmission, Math.Max(wearCabin, Math.Max(wearChassis, wearWheels)))) * 100.0,
            1);

        // Zone 5: Truck booleans & dashboard warnings
        bool parkingBrake = _buffer[OffParkBrake] != 0;
        bool engineBrake = _buffer[OffMotorBrake] != 0;
        bool airPressureWarning = _buffer[OffAirPressureWarning] != 0;
        bool airPressureEmergency = _buffer[OffAirPressureEmergency] != 0;
        bool fuelWarning = _buffer[OffFuelWarning] != 0;
        bool adblueWarning = _buffer[OffAdblueWarning] != 0;
        bool oilPressureWarning = _buffer[OffOilPressureWarning] != 0;
        bool waterTempWarning = _buffer[OffWaterTempWarning] != 0;
        bool batteryVoltageWarning = _buffer[OffBatteryVoltageWarning] != 0;
        bool blinkerLeft = _buffer[OffBlinkerLeftActive] != 0;
        bool blinkerRight = _buffer[OffBlinkerRightActive] != 0;
        bool lowBeam = _buffer[OffLightsBeamLow] != 0;
        bool highBeam = _buffer[OffLightsBeamHigh] != 0;
        bool hazard = _buffer[OffLightsHazard] != 0;

        // Zone 8: Truck world placement (double X/Y/Z + heading in turns)
        double posX = BitConverter.ToDouble(_buffer, OffCoordX);
        double posY = BitConverter.ToDouble(_buffer, OffCoordY);
        double posZ = BitConverter.ToDouble(_buffer, OffCoordZ);
        double headingTurns = BitConverter.ToDouble(_buffer, OffRotationX);

        // Zone 9: Fixed 64-byte UTF-8 config & job strings
        string truckBrand = ReadNullTerminatedUtf8(OffTruckBrand, StringSize, "Scania");
        string truckModel = ReadNullTerminatedUtf8(OffTruckName, StringSize, "Truck");
        string cargoName = ReadNullTerminatedUtf8(OffCargo, StringSize, string.Empty);
        string dstCity = ReadNullTerminatedUtf8(OffCityDst, StringSize, string.Empty);
        string dstCompany = ReadNullTerminatedUtf8(OffCompDst, StringSize, string.Empty);
        string srcCity = ReadNullTerminatedUtf8(OffCitySrc, StringSize, string.Empty);
        string srcCompany = ReadNullTerminatedUtf8(OffCompSrc, StringSize, string.Empty);

        // Zone 10 & Zone 12: Job income & active flag
        long jobIncome = (long)BitConverter.ToUInt64(_buffer, OffJobIncome);
        bool onJob = _buffer[OffOnJob] != 0 || !string.IsNullOrWhiteSpace(dstCity);
        double remainingDeliveryMin = onJob && deliveryDeadlineMinutes > gameMinutes
            ? deliveryDeadlineMinutes - gameMinutes
            : 0;

        // Zone 14: First connected trailer damage
        bool trailerAttached = _buffer[OffTrailer0Attached] != 0;
        float trailerCargoDmg = trailerAttached ? Clamp01(BitConverter.ToSingle(_buffer, OffTrailer0CargoDamage)) : 0f;
        float trailerChassisDmg = trailerAttached ? Clamp01(BitConverter.ToSingle(_buffer, OffTrailer0WearChassis)) : 0f;
        float trailerWheelsDmg = trailerAttached ? Clamp01(BitConverter.ToSingle(_buffer, OffTrailer0WearWheels)) : 0f;
        float trailerBodyDmg = trailerAttached ? Clamp01(BitConverter.ToSingle(_buffer, OffTrailer0WearBody)) : 0f;
        double trailerDamagePercent = trailerAttached
            ? Math.Round(Math.Max(trailerChassisDmg, Math.Max(trailerBodyDmg, trailerWheelsDmg)) * 100.0, 1)
            : 0.0;

        double navSpeedLimitKmh = speedLimitMs > 0 ? Math.Round(speedLimitMs * 3.6, 1) : 0;

        string[] days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
        int dayIdx = (int)((gameMinutes / 1440) % 7);
        int hh = (int)((gameMinutes % 1440) / 60);
        int mm = (int)(gameMinutes % 60);

        return new TelemetryFrameDto
        {
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            GamePaused = paused,
            Truck = new TruckDto
            {
                X = posX,
                Y = posY,
                Z = posZ,
                Heading = -headingTurns * Math.PI * 2.0,
                SpeedKmh = Math.Abs(speedMs) * 3.6,
                SpeedLimitKmh = navSpeedLimitKmh > 0 ? navSpeedLimitKmh : 80,
                Rpm = rpm,
                MaxRpm = maxRpm > 500f ? maxRpm : 2500f,
                Gear = displayedGear,
                CruiseControlKmh = cruiseControlMs > 0 ? cruiseControlMs * 3.6 : 0,
                FuelLiters = fuelLiters,
                FuelCapacityLiters = fuelCapacity > 50f ? fuelCapacity : 800f,
                FuelAvgConsumptionLPer100Km = fuelAvgLPerKm > 0 ? fuelAvgLPerKm * 100.0 : 32.0,
                FuelRangeKm = Math.Max(0, fuelRangeKm),
                AdblueLiters = adblueLiters,
                AdblueCapacityLiters = adblueCapacity > 5f ? adblueCapacity : 90f,
                AirPressurePsi = airPressure,
                OilTempC = oilTemp,
                OilPressurePsi = oilPressure,
                WaterTempC = waterTemp,
                BatteryVoltage = batteryVoltage,
                OdometerKm = odometerKm,
                RetarderLevel = retarderLevel,
                ParkingBrake = parkingBrake,
                EngineBrake = engineBrake,
                BlinkerLeft = blinkerLeft,
                BlinkerRight = blinkerRight,
                LightsLowBeam = lowBeam,
                LightsHighBeam = highBeam,
                LightsHazard = hazard,
                Brand = truckBrand,
                Model = truckModel,
                DamagePercent = truckDamagePercent,
                Wear = new WearDto
                {
                    Engine = wearEngine,
                    Transmission = wearTransmission,
                    Cabin = wearCabin,
                    Chassis = wearChassis,
                    Wheels = wearWheels
                },
                Warnings = new TruckWarningsDto
                {
                    FuelWarning = fuelWarning,
                    AdblueWarning = adblueWarning,
                    AirPressureWarning = airPressureWarning,
                    AirPressureEmergency = airPressureEmergency,
                    OilPressureWarning = oilPressureWarning,
                    WaterTemperatureWarning = waterTempWarning,
                    BatteryVoltageWarning = batteryVoltageWarning
                }
            },
            Trailer = new TrailerDto
            {
                Attached = trailerAttached,
                DamagePercent = trailerDamagePercent,
                ChassisDamage = trailerChassisDmg,
                BodyDamage = trailerBodyDmg,
                WheelsDamage = trailerWheelsDmg,
                CargoDamage = trailerCargoDmg
            },
            Job = new JobDto
            {
                OnJob = onJob,
                Active = onJob,
                Cargo = cargoName,
                CargoName = cargoName,
                CargoMassKg = Math.Round(cargoMassKg, 1),
                CargoMassTonnes = Math.Round(cargoMassKg / 1000.0, 1),
                SourceCity = srcCity,
                SourceCompany = srcCompany,
                DestinationCity = dstCity,
                DestinationCompany = dstCompany,
                Income = jobIncome,
                IncomeEur = jobIncome,
                JobDeadlineTime = deliveryDeadlineMinutes,
                RemainingDeliveryTime = remainingDeliveryMin,
                RemainingDeliveryMinutes = remainingDeliveryMin,
                CargoDamage = Math.Max(cargoDamage, trailerCargoDmg)
            },
            Driver = new DriverDto
            {
                NextRestStopMinutes = Math.Max(0, restStopMinutes),
                GameTimeLabel = $"{hh:D2}:{mm:D2}",
                GameDay = days[dayIdx]
            },
            Navigation = new NavigationDto
            {
                NavigationDistance = Math.Max(0, navDistanceM),
                NavigationTime = Math.Max(0, navTimeS),
                NavigationSpeedLimit = navSpeedLimitKmh,
                DistanceRemainingMeters = Math.Max(0, navDistanceM),
                TimeRemainingSeconds = Math.Max(0, navTimeS)
            }
        };
    }

    private static float Clamp01(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return 0f;
        return Math.Clamp(value, 0f, 1f);
    }

    private string ReadNullTerminatedUtf8(int offset, int maxLen, string fallback)
    {
        int len = 0;
        while (len < maxLen && offset + len < _buffer.Length && _buffer[offset + len] != 0)
            len++;
        if (len == 0) return fallback;
        return Encoding.UTF8.GetString(_buffer, offset, len).Trim();
    }

    private TelemetryFrameDto CreateDemoFrame()
    {
        _demoAngle += 0.025;
        return new TelemetryFrameDto
        {
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Truck = new TruckDto
            {
                X = -5600 + Math.Cos(_demoAngle) * 1800,
                Y = 120,
                Z = -1200 + Math.Sin(_demoAngle) * 1800,
                Heading = _demoAngle + Math.PI / 2,
                SpeedKmh = 80 + Math.Sin(_demoAngle * 3) * 2.5,
                SpeedLimitKmh = 80,
                Rpm = 1360,
                Gear = 12,
                CruiseControlKmh = 80,
                FuelLiters = 410,
                FuelCapacityLiters = 800,
                FuelAvgConsumptionLPer100Km = 31.8,
                FuelRangeKm = 1280,
                AdblueLiters = 64,
                AdblueCapacityLiters = 90,
                AirPressurePsi = 116,
                OilTempC = 89,
                OilPressurePsi = 54,
                WaterTempC = 84,
                BatteryVoltage = 27.9,
                OdometerKm = 148200,
                Brand = "Scania",
                Model = "S730 (Demo Mode)",
                DamagePercent = 4.0,
                Wear = new WearDto { Engine = 0.02, Transmission = 0.01, Cabin = 0.01, Chassis = 0.03, Wheels = 0.04 },
                Warnings = new TruckWarningsDto()
            },
            Trailer = new TrailerDto
            {
                Attached = true,
                DamagePercent = 1.0,
                ChassisDamage = 0.01,
                BodyDamage = 0.01,
                WheelsDamage = 0.01,
                CargoDamage = 0.0
            },
            Job = new JobDto
            {
                OnJob = true,
                Active = true,
                Cargo = "Precision Optics",
                CargoName = "Precision Optics",
                CargoMassKg = 15200,
                CargoMassTonnes = 15.2,
                SourceCity = "Frankfurt",
                SourceCompany = "EuroAcres",
                DestinationCity = "Milan",
                DestinationCompany = "Transinet",
                Income = 19200,
                IncomeEur = 19200,
                JobDeadlineTime = 18420,
                RemainingDeliveryTime = 760,
                RemainingDeliveryMinutes = 760,
                CargoDamage = 0
            },
            Driver = new DriverDto
            {
                NextRestStopMinutes = 420,
                GameTimeLabel = "22:15",
                GameDay = "Fri"
            },
            Navigation = new NavigationDto
            {
                NavigationDistance = 640000,
                NavigationTime = 29400,
                NavigationSpeedLimit = 80,
                DistanceRemainingMeters = 640000,
                TimeRemainingSeconds = 29400
            }
        };
    }

    public void Dispose()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
    }
}
