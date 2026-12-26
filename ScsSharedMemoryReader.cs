using System.IO.MemoryMappedFiles;
using System.Text;

namespace EuroNav.WindowsBridge;

/// <summary>
/// Reads Euro Truck Simulator 2 telemetry from RenCloud's scs-sdk-plugin
/// shared memory map (Local\SCSTelemetry, 32 KB layout, SDK v1.12+).
/// </summary>
public sealed class ScsSharedMemoryReader : IDisposable
{
    private const string SharedMemoryName = "Local\\SCSTelemetry";
    private const int BufferSize = 32 * 1024;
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

        // Zone 1 (0..39): SDK header & game time
        bool sdkActive = _buffer[0] != 0;
        if (!sdkActive) return null;
        bool paused = _buffer[4] != 0;
        uint gameMinutes = BitConverter.ToUInt32(_buffer, 36);

        // Zone 2 (500..699): Integer telemetry channels
        int restStopMinutes = BitConverter.ToInt32(_buffer, 504);
        int displayedGear = BitConverter.ToInt32(_buffer, 508);
        int retarderLevel = BitConverter.ToInt32(_buffer, 520);

        // Zone 3 (700..1499): Float telemetry channels (scs-sdk-plugin v1.12 layout)
        float speedMs = BitConverter.ToSingle(_buffer, 704);
        float rpm = BitConverter.ToSingle(_buffer, 708);
        float cruiseControlMs = BitConverter.ToSingle(_buffer, 720);
        float airPressure = BitConverter.ToSingle(_buffer, 736);
        float oilPressure = BitConverter.ToSingle(_buffer, 748);
        float oilTemp = BitConverter.ToSingle(_buffer, 752);
        float waterTemp = BitConverter.ToSingle(_buffer, 756);
        float batteryVoltage = BitConverter.ToSingle(_buffer, 760);
        float fuelLiters = BitConverter.ToSingle(_buffer, 764);
        float fuelAvgLPerKm = BitConverter.ToSingle(_buffer, 768);
        float adblueLiters = BitConverter.ToSingle(_buffer, 776);
        float odometerKm = BitConverter.ToSingle(_buffer, 804);
        float navDistanceM = BitConverter.ToSingle(_buffer, 812);
        float navTimeS = BitConverter.ToSingle(_buffer, 816);
        float speedLimitMs = BitConverter.ToSingle(_buffer, 820);

        float wearEngine = BitConverter.ToSingle(_buffer, 828);
        float wearTransmission = BitConverter.ToSingle(_buffer, 832);
        float wearCabin = BitConverter.ToSingle(_buffer, 836);
        float wearChassis = BitConverter.ToSingle(_buffer, 840);
        float wearWheels = BitConverter.ToSingle(_buffer, 844);
        float cargoDamage = BitConverter.ToSingle(_buffer, 848);

        // Zone 4 (1500..1699): Boolean flags
        bool parkingBrake = _buffer[1500] != 0;
        bool engineBrake = _buffer[1504] != 0;
        bool blinkerLeft = _buffer[1512] != 0;
        bool blinkerRight = _buffer[1513] != 0;
        bool lowBeam = _buffer[1520] != 0;
        bool highBeam = _buffer[1521] != 0;
        bool hazard = _buffer[1528] != 0;

        // Zone 5 (2200..2299): Truck world placement (double X/Y/Z + double heading/pitch/roll)
        double posX = BitConverter.ToDouble(_buffer, 2200);
        double posY = BitConverter.ToDouble(_buffer, 2208);
        double posZ = BitConverter.ToDouble(_buffer, 2216);
        double headingTurns = BitConverter.ToDouble(_buffer, 2224);

        // Zone 6 (2300..3999): Fixed 64-byte UTF-8 config & job strings
        string truckBrand = ReadNullTerminatedUtf8(2364, 64, "Scania");
        string truckModel = ReadNullTerminatedUtf8(2492, 64, "Truck");
        string cargoName = ReadNullTerminatedUtf8(2620, 64, string.Empty);
        string srcCity = ReadNullTerminatedUtf8(2876, 64, string.Empty);
        string dstCity = ReadNullTerminatedUtf8(3004, 64, string.Empty);
        string srcCompany = ReadNullTerminatedUtf8(3132, 64, string.Empty);
        string dstCompany = ReadNullTerminatedUtf8(3260, 64, string.Empty);

        // Capacities & Job income
        float fuelCapacity = Math.Max(400f, BitConverter.ToSingle(_buffer, 712));
        float maxRpm = Math.Max(2200f, BitConverter.ToSingle(_buffer, 716));
        float cargoMassKg = BitConverter.ToSingle(_buffer, 808);
        long jobIncome = BitConverter.ToInt64(_buffer, 4000);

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
                SpeedLimitKmh = speedLimitMs > 0 ? speedLimitMs * 3.6 : 80,
                Rpm = rpm,
                MaxRpm = maxRpm,
                Gear = displayedGear,
                CruiseControlKmh = cruiseControlMs * 3.6,
                FuelLiters = fuelLiters,
                FuelCapacityLiters = fuelCapacity,
                FuelAvgConsumptionLPer100Km = fuelAvgLPerKm > 0 ? fuelAvgLPerKm * 100.0 : 32.0,
                AdblueLiters = adblueLiters,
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
                Wear = new WearDto
                {
                    Engine = wearEngine,
                    Transmission = wearTransmission,
                    Cabin = wearCabin,
                    Chassis = wearChassis,
                    Wheels = wearWheels
                }
            },
            Job = new JobDto
            {
                Active = !string.IsNullOrWhiteSpace(dstCity),
                CargoName = cargoName,
                CargoMassTonnes = Math.Round(cargoMassKg / 1000.0, 1),
                SourceCity = srcCity,
                SourceCompany = srcCompany,
                DestinationCity = dstCity,
                DestinationCompany = dstCompany,
                IncomeEur = jobIncome,
                RemainingDeliveryMinutes = Math.Max(0, navTimeS / 60.0 + 180),
                CargoDamage = cargoDamage
            },
            Driver = new DriverDto
            {
                NextRestStopMinutes = Math.Max(0, restStopMinutes),
                GameTimeLabel = $"{hh:D2}:{mm:D2}",
                GameDay = days[dayIdx]
            },
            Navigation = new NavigationDto
            {
                DistanceRemainingMeters = navDistanceM,
                TimeRemainingSeconds = navTimeS
            }
        };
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
                AirPressurePsi = 116,
                OilTempC = 89,
                WaterTempC = 84,
                Brand = "Scania",
                Model = "S730 (Demo Mode)"
            },
            Job = new JobDto
            {
                Active = true,
                CargoName = "Precision Optics",
                CargoMassTonnes = 15.2,
                SourceCity = "Frankfurt",
                SourceCompany = "EuroAcres",
                DestinationCity = "Milan",
                DestinationCompany = "Transinet",
                IncomeEur = 19200,
                RemainingDeliveryMinutes = 760
            },
            Driver = new DriverDto
            {
                NextRestStopMinutes = 420,
                GameTimeLabel = "22:15",
                GameDay = "Fri"
            }
        };
    }

    public void Dispose()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
    }
}
