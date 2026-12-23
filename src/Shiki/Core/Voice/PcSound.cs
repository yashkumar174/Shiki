using System;
using NAudio.CoreAudioApi;

namespace Shiki.Core.Voice;

/// <summary>
/// Is this PC playing something out loud (a video, music, a call)? Only how loud it is, never what.
/// The microphone would hear it, and the people in a video aren't the ones to take requests from.
/// </summary>
public sealed class PcSound : IDisposable
{
    const double Loud = 0.012, StartsAfter = 1.2, EndsAfter = 4;
    static readonly PropertyKey FormFactor = new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    MMDevice? _device;
    bool _headphones;
    double _checked = double.MinValue, _since = double.NaN, _lastLoud = double.MinValue;

    public bool Playing { get; private set; }

    /// <summary>Call a few times a second.</summary>
    /// <param name="own">The cat itself is talking: that doesn't count.</param>
    public bool Look(bool own)
    {
        double now = Environment.TickCount64 / 1000.0;
        if (own) { Forget(); return false; }
        return Heard(Level(now), now);
    }

    /// <summary>A beep is over before it counts, and a pause between two sentences doesn't end it.</summary>
    internal bool Heard(double level, double now)
    {
        if (level > Loud)
        {
            // Loud again after a real silence: it starts counting afresh.
            if (double.IsNaN(_since) || now - _lastLoud > (Playing ? EndsAfter : 0.8)) _since = now;
            _lastLoud = now;
            if (now - _since >= StartsAfter) Playing = true;
        }
        else if (Playing && now - _lastLoud > EndsAfter) Forget();
        return Playing;
    }

    void Forget()
    {
        Playing = false;
        _since = double.NaN;
    }

    double Level(double now)
    {
        try
        {
            // The speakers may have changed (headphones plugged in): looked up again now and then.
            if (_device == null || now - _checked > 5)
            {
                _checked = now;
                _device?.Dispose();
                _device = null;
                using var devices = new MMDeviceEnumerator();
                _device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                // 3 headphones, 5 headset: the microphone doesn't hear those.
                _headphones = _device.Properties.Contains(FormFactor) && Convert.ToInt32(_device.Properties[FormFactor].Value) is 3 or 5;
            }
            return _headphones ? 0 : _device.AudioMeterInformation.MasterPeakValue;
        }
        catch (Exception)
        {
            // No speakers at all, or they went away just now.
            _device = null;
            return 0;
        }
    }

    public void Dispose() => _device?.Dispose();
}
