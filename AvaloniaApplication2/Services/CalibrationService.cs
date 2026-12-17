using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace AvaloniaApplication2.Services;

/// <summary>
/// Result container for Calibration operations.
/// </summary>
public class CalibrationResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string? MachineStatus { get; set; }
    public double[]? Timings { get; set; }
}

/// <summary>
/// Service communicating with the Raspberry Pi hardware controller
/// for status verification and powder/water dispensing calibration.
/// </summary>
public class CalibrationService
{
    private static readonly HttpClient _httpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(6)
    };

    public string ControllerIp => Drinks.ControllerIp;
    public int ControllerPort => MachineBits.ControllerPort;

    public string BaseUrl => MachineBits.BaseUrl;

    public CalibrationService()
    {
    }

    /// <summary>
    /// Gets current machine status code (e.g. B10, B6, B20, etc.) from GET /status.
    /// Does not wait in queue, returns real-time status.
    /// </summary>
    public async Task<(bool Success, string Status, string Error)> GetMachineStatusAsync()
    {
        try
        {
            string url = $"{BaseUrl}/status";
            using HttpResponseMessage response = await _httpClient.GetAsync(url);
            string content = (await response.Content.ReadAsStringAsync()).Trim();

            if (!response.IsSuccessStatusCode)
            {
                return (false, "", $"HTTP {(int)response.StatusCode}");
            }

            if (content.StartsWith('{'))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(content);
                    if (doc.RootElement.TryGetProperty("status", out JsonElement sEl) ||
                        doc.RootElement.TryGetProperty("Status", out sEl))
                    {
                        content = sEl.ToString();
                    }
                }
                catch (JsonException)
                {
                }
            }

            // Strip any JSON quotes or line breaks: e.g. "B10" -> B10
            string rawStatus = content.Trim('"', '\'', ' ', '\r', '\n', '\t');
            if (string.IsNullOrWhiteSpace(rawStatus))
            {
                return (false, "", "Empty status response from controller.");
            }

            return (true, rawStatus, "");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }

    /// <summary>
    /// Loads existing calibration from GET /getcalibration.
    /// Supports:
    /// - Object with Powder1..8 and Water1..8 keys (or wrapping timings/calibration/time array)
    /// - 8-element array [Powder1..Powder8]
    /// - 16-element interleaved array [Powder1, Water1, ..., Powder8, Water8]
    /// </summary>
    public async Task<CalibrationResult> GetCalibrationAsync()
    {
        double[] timings = Drinks.GetSavedCalibration();

        try
        {
            string url = $"{BaseUrl}/getcalibration";
            using HttpResponseMessage response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                return new CalibrationResult
                {
                    Success = false,
                    Message = $"Controller returned HTTP {(int)response.StatusCode}.",
                    Timings = timings
                };
            }

            string json = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(json))
            {
                return new CalibrationResult
                {
                    Success = false,
                    Message = "Empty calibration response from controller.",
                    Timings = timings
                };
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            bool parsedAny = ApplyCalibrationJson(root, timings);

            if (!parsedAny)
            {
                return new CalibrationResult
                {
                    Success = false,
                    Message = "Unrecognized calibration format from controller.",
                    Timings = timings
                };
            }

            // Persist loaded timings locally
            Drinks.SetSavedCalibration(timings);

            return new CalibrationResult
            {
                Success = true,
                Message = "Calibration loaded successfully.",
                Timings = timings
            };
        }
        catch (Exception ex)
        {
            return new CalibrationResult
            {
                Success = false,
                Message = $"Cannot connect to Raspberry Pi at {ControllerIp}:{ControllerPort} ({ex.Message}). Check connection.",
                Timings = timings
            };
        }
    }

    private static bool ApplyCalibrationJson(JsonElement root, double[] timings)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return ApplyCalibrationArray(root, timings);
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (string wrapperKey in new[] { "timings", "Timings", "calibration", "Calibration", "time", "Time", "data", "Data" })
        {
            if (root.TryGetProperty(wrapperKey, out JsonElement nested) && nested.ValueKind == JsonValueKind.Array)
            {
                if (ApplyCalibrationArray(nested, timings))
                    return true;
            }
        }

        bool anyUpdated = false;
        for (int m = 1; m <= 8; m++)
        {
            if ((root.TryGetProperty($"Powder{m}", out JsonElement pEl) ||
                 root.TryGetProperty($"powder{m}", out pEl)) &&
                TryReadPositiveDouble(pEl, out double pVal))
            {
                timings[m - 1] = pVal;
                anyUpdated = true;
            }

            if ((root.TryGetProperty($"Water{m}", out JsonElement wEl) ||
                 root.TryGetProperty($"water{m}", out wEl)) &&
                TryReadPositiveDouble(wEl, out double wVal))
            {
                timings[m + 7] = wVal;
                anyUpdated = true;
            }
        }

        return anyUpdated;
    }

    private static bool ApplyCalibrationArray(JsonElement arrayElement, double[] timings)
    {
        int count = arrayElement.GetArrayLength();
        if (count <= 0)
            return false;

        double[] raw = new double[Math.Min(count, 16)];
        int idx = 0;
        foreach (JsonElement item in arrayElement.EnumerateArray())
        {
            if (idx >= raw.Length) break;
            if (TryReadPositiveDouble(item, out double v))
                raw[idx] = v;
            idx++;
        }

        bool anyUpdated = false;
        if (count <= 8)
        {
            // 8-element array: Powder1..Powder8 only (preserve local Water timings).
            for (int c = 0; c < idx && c < 8; c++)
            {
                if (raw[c] > 0)
                {
                    timings[c] = raw[c];
                    anyUpdated = true;
                }
            }
            return anyUpdated;
        }

        // 16-element interleaved order from Raspberry Pi 5: [Powder1, Water1, ..., Powder8, Water8]
        for (int c = 0; c < 8; c++)
        {
            int pIdx = c * 2;
            int wIdx = pIdx + 1;
            if (pIdx < idx && raw[pIdx] > 0)
            {
                timings[c] = raw[pIdx];
                anyUpdated = true;
            }
            if (wIdx < idx && raw[wIdx] > 0)
            {
                timings[c + 8] = raw[wIdx];
                anyUpdated = true;
            }
        }

        return anyUpdated;
    }

    private static bool TryReadPositiveDouble(JsonElement element, out double value)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value) && value > 0)
            return true;

        if (element.ValueKind == JsonValueKind.String &&
            double.TryParse(element.GetString()?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            value > 0)
        {
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Validates machine status (must be idle B10) and sends interleaved Powder/Water pairs:
    /// GET /calibration?time=[p1,w1,p2,w2,p3,w3,p4,w4,p5,w5,p6,w6,p7,w7,p8,w8]
    /// (Input timings[0..7] = Powder 1..8, timings[8..15] = Water 1..8)
    /// </summary>
    public async Task<CalibrationResult> SaveCalibrationAsync(double[] timings)
    {
        // 1. Validation: Array size and positive numeric values
        if (timings == null || timings.Length != 16)
        {
            return new CalibrationResult
            {
                Success = false,
                Message = "Calibration requires all 16 values (8 powder, 8 water)."
            };
        }

        for (int i = 0; i < 16; i++)
        {
            if (timings[i] <= 0 || double.IsNaN(timings[i]) || double.IsInfinity(timings[i]))
            {
                string type = i < 8 ? $"Canister {i + 1} Powder" : $"Canister {i - 7} Water";
                return new CalibrationResult
                {
                    Success = false,
                    Message = $"Invalid value for {type}. Timings must be greater than zero."
                };
            }
        }

        // 2. Machine Idle Validation: Call GET /status and verify "B10"
        var (statusOk, status, statusErr) = await GetMachineStatusAsync();
        if (!statusOk)
        {
            return new CalibrationResult
            {
                Success = false,
                Message = $"Cannot connect to Raspberry Pi at {ControllerIp}:{ControllerPort}. Check connection.",
                MachineStatus = "OFFLINE"
            };
        }

        if (!string.Equals(status, MachineBits.StatusIdle, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(status, "B10", StringComparison.OrdinalIgnoreCase))
        {
            return new CalibrationResult
            {
                Success = false,
                Message = "Calibration is available only when the machine is idle.",
                MachineStatus = status
            };
        }

        // 3. Format all 16 values in Raspberry Pi 5 interleaved order: [P1, W1, P2, W2, ..., P8, W8]
        string[] formatted = new string[16];
        for (int c = 0; c < 8; c++)
        {
            formatted[c * 2] = timings[c].ToString("0.##", CultureInfo.InvariantCulture);
            formatted[c * 2 + 1] = timings[c + 8].ToString("0.##", CultureInfo.InvariantCulture);
        }
        string jsonArray = "[" + string.Join(",", formatted) + "]";

        // 4. Send GET /calibration?time=... with URL encoding
        try
        {
            string url = $"{BaseUrl}/calibration?time={Uri.EscapeDataString(jsonArray)}";
            using HttpResponseMessage response = await _httpClient.GetAsync(url);
            string responseText = (await response.Content.ReadAsStringAsync()).Trim();

            if (IsSaveControllerError(response, responseText, out string errorMsg))
            {
                return new CalibrationResult
                {
                    Success = false,
                    Message = errorMsg,
                    MachineStatus = status
                };
            }

            Drinks.SetSavedCalibration(timings);
            return new CalibrationResult
            {
                Success = true,
                Message = "Calibration saved and applied successfully.",
                MachineStatus = status,
                Timings = timings
            };
        }
        catch (Exception ex)
        {
            return new CalibrationResult
            {
                Success = false,
                Message = $"Cannot connect to Raspberry Pi at {ControllerIp}:{ControllerPort} ({ex.Message}). Check connection.",
                MachineStatus = status
            };
        }
    }

    private static bool IsSaveControllerError(HttpResponseMessage response, string responseText, out string errorMsg)
    {
        if (!response.IsSuccessStatusCode)
        {
            errorMsg = $"Controller returned HTTP {(int)response.StatusCode}: {responseText}";
            return true;
        }

        if (responseText.StartsWith('{'))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(responseText);
                if (doc.RootElement.TryGetProperty("success", out JsonElement sEl) &&
                    sEl.ValueKind == JsonValueKind.False)
                {
                    string msg = doc.RootElement.TryGetProperty("message", out JsonElement mEl) && mEl.ValueKind == JsonValueKind.String
                        ? (mEl.GetString() ?? responseText)
                        : responseText;
                    errorMsg = $"Controller response: {msg}";
                    return true;
                }
            }
            catch (JsonException)
            {
            }
        }

        if (responseText.Contains("INVALID", StringComparison.OrdinalIgnoreCase))
        {
            errorMsg = "Invalid calibration values.";
            return true;
        }

        if (responseText.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
            responseText.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
            responseText.Contains("BUSY", StringComparison.OrdinalIgnoreCase))
        {
            errorMsg = $"Controller response: {responseText}";
            return true;
        }

        errorMsg = "";
        return false;
    }
}
