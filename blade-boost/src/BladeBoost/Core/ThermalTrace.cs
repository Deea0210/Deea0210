using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BladeBoost.Hardware;

namespace BladeBoost.Core;

/// <summary>
/// One CSV line per sensor tick, for working out after the fact why the fans ran.
///
/// It is off unless <see cref="AppPaths.TraceFlag"/> exists, so when nobody is
/// debugging it costs one file-exists check a second and nothing else. Create
/// trace.on to start and delete it to stop; neither needs a restart.
///
/// Read the output with one warning in mind: <b>fan_setpoint is not a fan speed.</b>
/// It comes from the Razer CmdGetFanRpm register, which keeps reporting the last
/// value written to it even after the fans go back to automatic, so it can read
/// 5,200 over a cold chip on a freshly started process. A value that repeats
/// exactly for many consecutive seconds is a register, not a measurement. The
/// honest column is curve_rpm, which is what the curve is actually asking for,
/// 0 meaning automatic.
/// </summary>
internal static class ThermalTrace
{
    private const string Header =
        "time,cpu_c,cpu_load_pct,cpu_w,gpu_c,gpu_load_pct,curve_rpm,fan_setpoint";

    /// <summary>Cap on the file. Past this the oldest half is dropped.</summary>
    private const long MaxBytes = 20L * 1024 * 1024;

    /// <summary>Checking the size every tick would be wasteful; once a minute is plenty.</summary>
    private const int SizeCheckTicks = 60;

    private static readonly object Gate = new();
    private static int _ticks;

    /// <summary>Appends one line if tracing is on. Never throws.</summary>
    public static void Add(SensorReading r, int curveRpm, int fanSetpoint)
    {
        try
        {
            if (!File.Exists(AppPaths.TraceFlag))
            {
                return;
            }
            lock (Gate)
            {
                AppPaths.EnsureFolder();
                if (!File.Exists(AppPaths.TraceFile))
                {
                    File.WriteAllText(AppPaths.TraceFile, Header + Environment.NewLine);
                    _ticks = 0;
                }
                else if (++_ticks >= SizeCheckTicks)
                {
                    _ticks = 0;
                    Trim();
                }
                File.AppendAllText(
                    AppPaths.TraceFile, Line(r, curveRpm, fanSetpoint) + Environment.NewLine);
            }
        }
        catch
        {
            // Tracing must never break the app.
        }
    }

    private static string Line(SensorReading r, int curveRpm, int fanSetpoint) => string.Join(',',
        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        One(r.CpuTemp), One(r.CpuLoad), One(r.CpuPower),
        One(r.GpuTemp), One(r.GpuLoad),
        curveRpm.ToString(CultureInfo.InvariantCulture),
        fanSetpoint.ToString(CultureInfo.InvariantCulture));

    /// <summary>One decimal place, invariant, and blank rather than 0 when unreadable.</summary>
    private static string One(float? value) =>
        value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "";

    /// <summary>Drops the oldest half, keeping the header, so a long trace cannot fill the disk.</summary>
    private static void Trim()
    {
        var file = new FileInfo(AppPaths.TraceFile);
        if (!file.Exists || file.Length <= MaxBytes)
        {
            return;
        }
        var lines = File.ReadAllLines(AppPaths.TraceFile);
        if (lines.Length < 4)
        {
            return;
        }
        var kept = new List<string> { Header };
        kept.AddRange(lines[(1 + ((lines.Length - 1) / 2))..]);
        File.WriteAllLines(AppPaths.TraceFile, kept);
    }
}
