using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Services;

/// <summary>
/// Machine status codes and endpoints for Raspberry Pi 5 hardware controller:
/// 
/// Order of bits for one drink:
/// B6 (busy) -> B20 (pickup wait / LED blinking) -> B21 (picked up) -> B10 (complete and idle)
/// If glass fails: B6 -> B3 (sorry page)
/// 
/// 16-Bit Packet Structure (0-based indices 0..15):
/// - Index 0  (Canister 1)  : Milk (1 if Milk is selected, 0 otherwise)
/// - Index 1  (Canister 2)  : Whey Protein Flavour 1 - Rich Chocolate (Drink 1)
/// - Index 2  (Canister 3)  : Whey Protein Flavour 2 - French Vanilla Creme (Drink 2)
/// - Index 3  (Canister 4)  : Whey Protein Flavour 3 - Blue Tokai Coffee (Drink 3)
/// - Index 4  (Canister 5)  : Whey Protein Flavour 4 - Chocolate Hazelnut (Drink 4)
/// - Index 5  (Canister 6)  : Pre-Workout (Drink 5 or Pre-Workout add-on)
/// - Index 6  (Canister 7)  : Creatine (Drink 6 or Creatine add-on on Whey Protein)
/// - Index 7  (Canister 8)  : Yeast Protein (Drink 7)
/// - Index 8  (Canister 9)  : Empty (0)
/// - Index 9  (Canister 10) : Empty (0)
/// - Index 10               : Empty (0)
/// - Index 11               : Empty (0)
/// - Bit 13 (Index 12)      : Child Water pump bit (1 for Child Water, 0 for Normal Water)
/// - Bit 14 (Index 13)      : Normal Water pump bit (1 for Normal Water, 0 for Child Water)
/// - Bit 15 (Index 14)      : Empty (0)
/// - Bit 16 (Index 15)      : Empty (0)
/// 
/// Pump logic (Bit 13 / Index 12 &amp; Bit 14 / Index 13):
/// - Child Water  : Bit 13 (Index 12) = 1, Bit 14 (Index 13) = 0
/// - Normal Water : Bit 13 (Index 12) = 0, Bit 14 (Index 13) = 1
/// 
/// All bits default to 0 when unselected.
/// 
/// Scoop String:
/// - (3.5), (1), (200), etc.
/// 
/// Example (Menu 3 / Canister 3 / Index 2 + Normal Water):
/// GET /sendbits?bits=(0,0,1,0,0,0,0,0,0,0,0,0,0,1,0,0)&amp;drink=(0,0,1,0,0,0,0,0,0,0,0,0,0,1,0,0)&amp;scoop=(1)
/// </summary>
public static class MachineBits
{
    // ---------------- Packet Sizes ----------------
    public const int TotalBits = 16;
    public const int TotalBits15 = 15;
    public const int TotalBits13 = 13;

    // ---------------- 16-Bit Indices (0-based) ----------------
    public const int IndexMilk = 0;                  // Index 0  (Canister 1): Milk
    public const int IndexWheyRichChocolate = 1;     // Index 1  (Canister 2): Whey Flavour 1 - Rich Chocolate (Drink 1)
    public const int IndexWheyVanilla = 2;           // Index 2  (Canister 3): Whey Flavour 2 - Vanilla Creme (Drink 2)
    public const int IndexWheyTokaiCoffee = 3;       // Index 3  (Canister 4): Whey Flavour 3 - Tokai Coffee (Drink 3)
    public const int IndexWheyHazelnut = 4;          // Index 4  (Canister 5): Whey Flavour 4 - Hazelnut (Drink 4)
    public const int IndexPreWorkout = 5;            // Index 5  (Canister 6): Pre-workout (Drink 5 or Add-on)
    public const int IndexCreatine = 6;              // Index 6  (Canister 7): Creatine (Drink 6 or Add-on on Whey)
    public const int IndexYeastProtein = 7;          // Index 7  (Canister 8): Yeast Protein (Drink 7)
    public const int IndexEmpty1 = 8;                // Index 8  (Canister 9): Empty (0)
    public const int IndexEmpty2 = 9;                // Index 9  (Canister 10): Empty (0)
    public const int IndexEmpty3 = 10;               // Index 10 : Empty (0)
    public const int IndexEmpty4 = 11;               // Index 11 : Empty (0)
    public const int IndexChildWater = 12;           // Bit 13 (Index 12): Child Water (1 = Child, 0 = Normal)
    public const int IndexNormalWater = 13;          // Bit 14 (Index 13): Normal Water (1 = Normal, 0 = Child)
    public const int IndexEmpty15 = 14;              // Index 14 : Empty (0)
    public const int IndexEmpty16 = 15;              // Index 15 : Empty (0)

    // ---------------- Machine status (/getbits) ----------------
    public const string StatusBusy = "B6";            // Machine busy preparing
    public const string StatusPickupWait = "B20";     // Pickup LED blinking, drink ready for pickup
    public const string StatusReady = "B20";          // Alias for B20 (Drink ready in chamber)
    public const string StatusPickedUp = "B21";       // Glass picked up from chamber
    public const string StatusPickup = "B21";         // Alias for B21
    public const string StatusIdle = "B10";           // Order complete and machine idle
    public const string StatusGlassFailed = "B3";     // Glass dispense failed
    public const string StatusPowderFailed = "B7";    // Legacy powder failed
    public const string StatusError = "B5";           // General machine error

    // ---------------- Legacy aliases ----------------
    public const string LegacyReady = "B12";

    // ---------------- Door status (/door) ----------------
    public const string DoorClose = "B14";
    public const string DoorOpen = "B15";

    // ---------------- WiFi configuration (/config) ----------------
    public const string WifiSuccess = "B2";
    public const string WifiFailed = "B4";

    // ---------------- Root ping (/) ----------------
    public const string Ping = "B11";

    // ---------------- Controller Network Configuration ----------------
    public static string ControllerHost => Drinks.ControllerIp;
    public const int ControllerPort = 5000;
    public static string BaseUrl => $"http://{ControllerHost}:{ControllerPort}";

    // Dedicated clients: short timeout for /sendbits and /status (1s poll), long timeout for /getbits (30s) and /drinktime (40s)
    private static readonly HttpClient ShortControllerClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(2)
    };

    private static readonly HttpClient LongPollControllerClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(45)
    };

    public const int StatusPollIntervalMilliseconds = 1000;
    public const int RescanDelayMilliseconds = 5000;

    /// <summary>
    /// Parses the numeric scoop size from a scoop label (e.g. "3.5", "1 scoop", "1.5 scoops", "1 scoop (3g)", "3g", "200g", "3,1").
    /// Falls back to multiplier if no number is found in the label.
    /// </summary>
    public static double ParseScoopSize(string? label, double multiplier = 1.0)
    {
        if (string.IsNullOrWhiteSpace(label))
            return multiplier > 0 ? multiplier : 1.0;

        string cleaned = label.Trim().Replace(',', '.');

        // Check for scoop count first: e.g. "1 scoop", "1.5 scoops", "1 scoop (3g)", "2 scoops (6g)", "3 scoops (9g)"
        Match scoopMatch = Regex.Match(cleaned, @"(\d+(?:\.\d+)?)\s*scoops?\b", RegexOptions.IgnoreCase);
        if (scoopMatch.Success && double.TryParse(scoopMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double scoopParsed))
        {
            return scoopParsed;
        }

        // Check for grams pattern: e.g. "3g", "6g", "9g", "12g", "15g", "200g"
        Match gramMatch = Regex.Match(cleaned, @"(\d+(?:\.\d+)?)\s*(?:gr|g)\b", RegexOptions.IgnoreCase);
        if (gramMatch.Success && double.TryParse(gramMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gramParsed))
        {
            return gramParsed;
        }

        // Extract first numeric integer or decimal: e.g. "3.5", "200", "1.5", "3", "3.1"
        Match match = Regex.Match(cleaned, @"\d+(\.\d+)?");
        if (match.Success && double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
        {
            return parsed;
        }

        return multiplier > 0 ? multiplier : 1.0;
    }

    /// <summary>
    /// Creates the 16-value hardware array (indices 0..15) where the selected drink/flavour bit
    /// carries the chosen scoop size (e.g. 1, 1.5, 2, 3, 6, 9, 12, 15):
    /// Index 0      : Milk (1 if selected)
    /// Index 1      : Whey Flavour 1 - Rich Chocolate (Drink 1: scoopSize)
    /// Index 2      : Whey Flavour 2 - Vanilla Creme (Drink 2: scoopSize)
    /// Index 3      : Whey Flavour 3 - Blue Tokai Coffee (Drink 3: scoopSize)
    /// Index 4      : Whey Flavour 4 - Chocolate Hazelnut (Drink 4: scoopSize)
    /// Index 5      : Pre-workout (Drink 5: scoopSize, or 1 if add-on)
    /// Index 6      : Creatine (Drink 6: scoopSize, or 1 if Creatine Add-on on Whey)
    /// Index 7      : Yeast Protein (Drink 7: scoopSize)
    /// Index 8..11  : Empty (0)
    /// Bit 13, 14 (Indices 12, 13) : Pump bits -> Child Water: (1, 0), Normal Water: (0, 1)
    /// Index 14, 15 : Empty (0)
    /// </summary>
    public static double[] CreateBitsValues16(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        double[] bits = new double[TotalBits];

        // All bits default to 0 until the user selects options
        if (drinkId <= 0 && string.IsNullOrWhiteSpace(baseType) && string.IsNullOrWhiteSpace(waterType) && !addCreatine && !addPreWorkout)
        {
            return bits;
        }

        double effectiveScoop = scoopSize > 0 ? scoopSize : 1.0;
        bool isMilk = string.Equals(baseType, "Milk", StringComparison.OrdinalIgnoreCase);

        // Index 0 (Canister 1): Milk
        if (isMilk)
        {
            bits[IndexMilk] = 1;
        }

        // Indices 1-4 (Canisters 2-5): Whey Protein flavours 1-4 carry the selected scoop value
        if (drinkId == 1) bits[IndexWheyRichChocolate] = effectiveScoop;
        if (drinkId == 2) bits[IndexWheyVanilla] = effectiveScoop;
        if (drinkId == 3) bits[IndexWheyTokaiCoffee] = effectiveScoop;
        if (drinkId == 4) bits[IndexWheyHazelnut] = effectiveScoop;

        // Index 5 (Canister 6): Pre-workout maps 3g->1, 6g->2, 9g->3, 12g->4, 15g->5 (or 1 as add-on)
        if (drinkId == 5)
            bits[IndexPreWorkout] = MapPreWorkoutScoopBit(effectiveScoop);
        else if (addPreWorkout)
            bits[IndexPreWorkout] = 1;

        // Index 6 (Canister 7): Creatine carries scoopSize when selected as drink, or 1 as add-on
        if (drinkId == 6)
            bits[IndexCreatine] = effectiveScoop;
        else if (addCreatine)
            bits[IndexCreatine] = 1;

        // Index 7 (Canister 8): Yeast Protein carries the selected scoop value
        if (drinkId == 7)
        {
            bits[IndexYeastProtein] = effectiveScoop;
        }

        // Indices 8, 9, 10, 11: Empty (0)
        bits[IndexEmpty1] = 0;
        bits[IndexEmpty2] = 0;
        bits[IndexEmpty3] = 0;
        bits[IndexEmpty4] = 0;

        // Pump bits apply to both Water-only and Milk-powder orders:
        // Bit 13 (Index 12): Child Water (default) -> (1, 0)
        // Bit 14 (Index 13): Normal Water          -> (0, 1)
        bool isNormalWater =
            string.Equals(waterType, "Normal Water", StringComparison.OrdinalIgnoreCase)
         || string.Equals(waterType, "NormalWater", StringComparison.OrdinalIgnoreCase)
         || string.Equals(baseType, "Normal Water", StringComparison.OrdinalIgnoreCase)
         || string.Equals(baseType, "NormalWater", StringComparison.OrdinalIgnoreCase);

        if (isNormalWater)
        {
            bits[IndexChildWater] = 0;  // Bit 13 (Index 12) = 0
            bits[IndexNormalWater] = 1; // Bit 14 (Index 13) = 1 (Normal Water)
        }
        else
        {
            bits[IndexChildWater] = 1;  // Bit 13 (Index 12) = 1 (Child Water / Default)
            bits[IndexNormalWater] = 0; // Bit 14 (Index 13) = 0
        }

        // Indices 14, 15: Empty (0)
        bits[IndexEmpty15] = 0;
        bits[IndexEmpty16] = 0;

        return bits;
    }

    private static double MapPreWorkoutScoopBit(double scoopSize)
    {
        if (Math.Abs(scoopSize - 3.0) < 0.01) return 1.0;
        if (Math.Abs(scoopSize - 6.0) < 0.01) return 2.0;
        if (Math.Abs(scoopSize - 9.0) < 0.01) return 3.0;
        if (Math.Abs(scoopSize - 12.0) < 0.01) return 4.0;
        if (Math.Abs(scoopSize - 15.0) < 0.01) return 5.0;
        return scoopSize;
    }

    /// <summary>
    /// Creates the 16-bit integer array (indices 0..15) for backwards compatibility.
    /// </summary>
    public static int[] CreateBitsArray16(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        double[] values = CreateBitsValues16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        return values.Select(v => (int)Math.Round(v, MidpointRounding.AwayFromZero)).ToArray();
    }

    /// <summary>
    /// Creates the 15-bit integer array (bits 1 to 15) for backwards compatibility.
    /// </summary>
    public static int[] CreateBitsArray15(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false)
    {
        int[] bits16 = CreateBitsArray16(drinkId, baseType, waterType, addCreatine, addPreWorkout);
        int[] bits15 = new int[TotalBits15];
        Array.Copy(bits16, bits15, TotalBits15);
        return bits15;
    }

    /// <summary>
    /// Formats a numeric array as "(b0,b1,b2,...)".
    /// </summary>
    public static string FormatBitsPacket(double[] bits)
    {
        return "(" + string.Join(",", bits.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) + ")";
    }

    /// <summary>
    /// Formats an integer array as "(b0,b1,b2,...)".
    /// </summary>
    public static string FormatBitsPacket(int[] bits)
    {
        return "(" + string.Join(",", bits) + ")";
    }

    /// <summary>
    /// Formats the 16-bit packet string with the scoop value assigned to the selected drink bit:
    /// e.g. "(0,0,0,0,0,3,0,0,0,0,0,0,1,0,0,0)"
    /// </summary>
    public static string CreateBitsPacketString16(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        double[] bits = CreateBitsValues16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        return FormatBitsPacket(bits);
    }

    /// <summary>
    /// Formats the 15-bit packet string (bits 1 to 15):
    /// e.g. "(0,0,1,0,0,0,0,0,0,0,0,1,0,0,0)"
    /// </summary>
    public static string CreateBitsPacketString15(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        double[] bits16 = CreateBitsValues16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        double[] bits15 = new double[TotalBits15];
        Array.Copy(bits16, bits15, TotalBits15);
        return FormatBitsPacket(bits15);
    }

    /// <summary>
    /// Formats the 13-bit packet string (bits 1 to 13):
    /// e.g. "(0,0,1,0,0,0,0,0,0,0,0,1,0)"
    /// </summary>
    public static string CreateBitsPacketString13(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        double[] bits16 = CreateBitsValues16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        double[] bits13 = new double[TotalBits13];
        Array.Copy(bits16, bits13, TotalBits13);
        return FormatBitsPacket(bits13);
    }

    /// <summary>
    /// Builds the drink packet string (defaulting to the full 16-bit string).
    /// </summary>
    public static string CreateDrinkPacketString(
        int drinkId,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false,
        double scoopSize = 1.0)
    {
        return CreateBitsPacketString16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
    }

    /// <summary>
    /// Builds the drink packet string using CurrentOrder state (including CurrentOrder.ScoopSize).
    /// </summary>
    public static string CreateDrinkPacketString()
    {
        double scoopSize = CurrentOrder.ScoopSize > 0
            ? CurrentOrder.ScoopSize
            : ParseScoopSize(CurrentOrder.ScoopLabel, CurrentOrder.ScoopMultiplier);

        return CreateBitsPacketString16(
            CurrentOrder.DrinkId,
            CurrentOrder.Base,
            CurrentOrder.WaterType,
            CurrentOrder.AddCreatine,
            CurrentOrder.AddPreWorkout,
            scoopSize);
    }

    /// <summary>
    /// Formats the scoop packet string:
    /// e.g. "(3.5)" for scoop 3.5, "(1)" for 1 scoop, "(200)" for 200g.
    /// </summary>
    public static string CreateScoopPacketString(double scoopSize)
    {
        return "(" + scoopSize.ToString("0.##", CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    /// Formats the scoop packet string using the scoop label and multiplier:
    /// e.g. "(3.5)"
    /// </summary>
    public static string CreateScoopPacketString(string? scoopLabel, double scoopMultiplier)
    {
        double scoopSize = ParseScoopSize(scoopLabel, scoopMultiplier);
        return CreateScoopPacketString(scoopSize);
    }

    /// <summary>
    /// Legacy 16-bit integer packet builder for backwards compatibility.
    /// Uses the 16-bit hardware schema.
    /// </summary>
    public static int[] CreateBitsPacket(int drinkId, string? baseType)
    {
        return CreateBitsArray16(drinkId, baseType, null, false);
    }

    /// <summary>
    /// Formats the combined bits string for backwards compatibility.
    /// </summary>
    public static string CreateBitsPacketString(int drinkId, double scoopSize, string? baseType)
    {
        return CreateBitsPacketString16(drinkId, baseType, null, false, false, scoopSize);
    }

    /// <summary>
    /// Sends the drink packet (16-bit & 13-bit) and scoop packet to the Raspberry Pi 5 Flask controller.
    /// </summary>
    public static async Task<string?> SendDrinkBitsAsync(
        HttpClient httpClient,
        int drinkId,
        double scoopSize,
        string? baseType,
        string? waterType = null,
        bool addCreatine = false,
        bool addPreWorkout = false)
    {
        string packet16 = CreateBitsPacketString16(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        string packet13 = CreateBitsPacketString13(drinkId, baseType, waterType, addCreatine, addPreWorkout, scoopSize);
        string scoopPacket = CreateScoopPacketString(scoopSize);

        string enc16 = Uri.EscapeDataString(packet16);
        string enc13 = Uri.EscapeDataString(packet13);
        string encScoop = Uri.EscapeDataString(scoopPacket);

        // Include 16-bit packet in bits and drink, 13-bit in bits13, and scoop
        string url = $"{BaseUrl}/sendbits?bits={enc16}&drink={enc16}&bits13={enc13}&scoop={encScoop}";

        try
        {
            HttpResponseMessage response = await httpClient.GetAsync(url);
            string result = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[SEND BITS] 16-Bit: {packet16}, 13-Bit: {packet13}, Scoop: {scoopPacket} -> {result}");
            return result;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SEND BITS ERROR] {packet16} -> {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Overload for sending drink bits using CurrentOrder state.
    /// </summary>
    public static Task<string?> SendDrinkBitsAsync(HttpClient httpClient, int drinkId, double scoopSize, string? baseType)
    {
        return SendDrinkBitsAsync(httpClient, drinkId, scoopSize, baseType, null, false);
    }

    /// <summary>
    /// Overload for sending drink bits using scoop label and multiplier.
    /// </summary>
    public static Task<string?> SendDrinkBitsAsync(HttpClient httpClient, int drinkId, string? scoopLabel, double scoopMultiplier, string? baseType)
    {
        double scoopSize = ParseScoopSize(scoopLabel, scoopMultiplier);
        return SendDrinkBitsAsync(httpClient, drinkId, scoopSize, baseType, null, false);
    }

    /// <summary>
    /// Legacy overload for sending drink bits with default 1 scoop.
    /// </summary>
    public static Task<string?> SendDrinkBitsAsync(HttpClient httpClient, int drinkId, string? baseType)
    {
        return SendDrinkBitsAsync(httpClient, drinkId, 1.0, baseType, null, false);
    }

    /// <summary>
    /// Queries the controller for the real-time door status via GET /door.
    /// Returns "B14" (Door Closed), "B15" (Door Open), or null on non-success status code.
    /// Uses existing machine IP configuration via BaseUrl.
    /// </summary>
    public static async Task<string?> GetDoorStatusAsync(HttpClient httpClient, CancellationToken cancellationToken = default)
    {
        string url = $"{BaseUrl}/door";
        using HttpResponseMessage response = await httpClient.GetAsync(url, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            string code = CleanControllerResponse(await response.Content.ReadAsStringAsync(cancellationToken));
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
        return null;
    }

    /// <summary>
    /// Safely queries the controller for the real-time door status via GET /door using the short timeout client.
    /// Returns "B14" (Door Closed), "B15" (Door Open), or null when unreachable/timeout.
    /// </summary>
    public static async Task<string?> GetDoorStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await GetDoorStatusAsync(ShortControllerClient, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Determines whether the door-open warning should be shown based on the latest /door status:
    /// - "B14" (DoorClose) closes the warning.
    /// - Any other non-empty status (e.g. "B15" DoorOpen) shows the warning.
    /// - null/empty (offline or transient failure) preserves the current warning state so an active warning only closes on B14.
    /// </summary>
    public static bool ShouldShowDoorWarning(bool currentlyShowing, string? doorStatus)
    {
        if (string.IsNullOrWhiteSpace(doorStatus))
            return currentlyShowing;

        return !string.Equals(doorStatus.Trim(), DoorClose, StringComparison.OrdinalIgnoreCase);
    }

    private static string CleanControllerResponse(string? raw)
    {
        return (raw ?? string.Empty).Trim('"', '\'', ' ', '\r', '\n', '\t');
    }

    /// <summary>
    /// Reads the immediate machine status code via GET /status (does not wait or pop the queue).
    /// Returns e.g. "B10", "B6", "B20", "B21", "B3", or null on failure.
    /// </summary>
    public static async Task<string?> GetStatusBitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await ShortControllerClient.GetAsync($"{BaseUrl}/status", cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            string code = CleanControllerResponse(await response.Content.ReadAsStringAsync(cancellationToken));
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Reads and pops the next queued status code via GET /getbits (waits up to 30s on the Pi).
    /// Returns e.g. "B6", "B20", "B21", "B10", "B3", or null on error/timeout.
    /// </summary>
    public static async Task<string?> GetNextQueuedBitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await LongPollControllerClient.GetAsync($"{BaseUrl}/getbits", cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            string code = CleanControllerResponse(await response.Content.ReadAsStringAsync(cancellationToken));
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Calls GET /drinktime (waits up to 40s on the Pi for glass dispense result).
    /// Returns "T&lt;sec&gt;", "B3", "B6", "INVALID", or null on error/timeout.
    /// </summary>
    public static async Task<string?> GetDrinkTimeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await LongPollControllerClient.GetAsync($"{BaseUrl}/drinktime", cancellationToken);
            string code = CleanControllerResponse(await response.Content.ReadAsStringAsync(cancellationToken));
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Calls GET /actualtime after B20 to read the measured preparation time ("A&lt;sec&gt;").
    /// </summary>
    public static async Task<string?> GetActualTimeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await ShortControllerClient.GetAsync($"{BaseUrl}/actualtime", cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            string code = CleanControllerResponse(await response.Content.ReadAsStringAsync(cancellationToken));
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a prefixed integer duration such as "T52" (prefix 'T') or "A49" (prefix 'A').
    /// </summary>
    public static bool TryParsePrefixedSeconds(string? code, char prefix, out int seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(code))
            return false;

        string trimmed = CleanControllerResponse(code);
        if (trimmed.Length < 2 || char.ToUpperInvariant(trimmed[0]) != char.ToUpperInvariant(prefix))
            return false;

        return int.TryParse(trimmed.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds) && seconds >= 0;
    }

    /// <summary>
    /// Waits until a bit matching <paramref name="isTargetBit"/> is received from the Raspberry Pi 5.
    /// Polls /status every 1 second alongside queued /getbits reads so status codes
    /// (B10, B6, B3, B20, B21) are received promptly and never missed.
    /// Never returns without receiving a matching bit (unless cancelled).
    /// </summary>
    public static async Task<string> WaitForBitWithRescanAsync(
        Func<string, bool> isTargetBit,
        Action<string>? onBitObserved = null,
        Func<string, bool>? drainImmediately = null,
        CancellationToken cancellationToken = default)
    {
        // First immediate check on /status in case the controller already reached the target bit
        string? initialStatus = await GetStatusBitAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(initialStatus))
        {
            onBitObserved?.Invoke(initialStatus);
            if (isTargetBit(initialStatus))
            {
                return initialStatus;
            }
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken linkedToken = linkedCts.Token;
        string? matchedBit = null;
        object gate = new object();

        void TryAccept(string? bit)
        {
            if (string.IsNullOrWhiteSpace(bit))
                return;

            onBitObserved?.Invoke(bit);
            if (isTargetBit(bit))
            {
                lock (gate)
                {
                    if (matchedBit == null)
                    {
                        matchedBit = bit;
                        linkedCts.Cancel();
                    }
                }
            }
        }

        // Loop A: Pop queued bits via /getbits
        Task queuedTask = Task.Run(async () =>
        {
            while (!linkedToken.IsCancellationRequested)
            {
                string? code = await GetNextQueuedBitAsync(linkedToken);
                if (!string.IsNullOrWhiteSpace(code))
                {
                    TryAccept(code);
                    if (linkedToken.IsCancellationRequested)
                        break;

                    // Immediately drain another queued code if caller marked this bit as stale/drainable
                    if (drainImmediately != null && drainImmediately(code))
                        continue;
                }

                // Try again after 1 second
                await Task.Delay(StatusPollIntervalMilliseconds, linkedToken);
            }
        }, linkedToken);

        // Loop B: Poll /status every 1 second
        Task statusRescanTask = Task.Run(async () =>
        {
            while (!linkedToken.IsCancellationRequested)
            {
                await Task.Delay(StatusPollIntervalMilliseconds, linkedToken);
                string? code = await GetStatusBitAsync(linkedToken);
                TryAccept(code);
            }
        }, linkedToken);

        try
        {
            await Task.WhenAll(queuedTask, statusRescanTask);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && matchedBit != null)
        {
            // Expected cancellation once target bit is received
        }

        return matchedBit ?? string.Empty;
    }
}
