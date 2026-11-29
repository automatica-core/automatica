using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Automatica.Core.Base.IO;
using Automatica.Core.Control.Base;
using Automatica.Core.EF.Models;
using Automatica.Core.Logic;
using Microsoft.Extensions.Logging;

namespace P3.Logic.Sonos.SonosControl;

/// <remarks>A control (<see cref="IControl"/>): the audio central picks its players from the controls.</remarks>
public class SonosControlLogic : Automatica.Core.Logic.Logic, IControl
{
    private readonly ILogicContext _context;

    //Inputs
    private readonly RuleInterfaceInstance _playPauseTrigger;
    private readonly RuleInterfaceInstance _playDefaultTrigger;
    private readonly RuleInterfaceInstance _playPauseInputState;
    private readonly RuleInterfaceInstance _volume;
    private readonly RuleInterfaceInstance _volumeIncrement;
    private readonly RuleInterfaceInstance _volumeDecrement;
    private readonly RuleInterfaceInstance _next;
    private readonly RuleInterfaceInstance _prev;
    private readonly RuleInterfaceInstance _radioStationInput;
    private readonly RuleInterfaceInstance _mediaUrlInput;

    //Params
    private readonly RuleInterfaceInstance _volumeOnPlay;
    private readonly RuleInterfaceInstance _radioStation;
    private readonly RuleInterfaceInstance _maxVolume;
    private readonly RuleInterfaceInstance _playMediaDuration;
    private readonly RuleInterfaceInstance _playMediaCount;

    //Outputs
    private readonly RuleInterfaceInstance _playOutputStatus;
    private readonly RuleInterfaceInstance _pauseOutputStatus;
    private readonly RuleInterfaceInstance _volumeOutputStatus;
    private readonly RuleInterfaceInstance _radioStationOutputValue;
    private readonly RuleInterfaceInstance _nextOutput;
    private readonly RuleInterfaceInstance _prevOutput;


    private readonly RuleInterfaceInstance _playMediaUrlInput;
    private readonly RuleInterfaceInstance _playMediaUrlAndStartInput;
    private readonly RuleInterfaceInstance _playMediaUrlTrigger;
    private readonly RuleInterfaceInstance _playMediaUrlOutput;
    private readonly RuleInterfaceInstance _playMediaVolume;
    private readonly RuleInterfaceInstance _playMediaEnabled;

    private long _volumeOnPlayValue;
    private string _radioStationValue;
    private long _maxVolumeValue;
    private int _playMediaDurationValue = 2000;
    private int _playMediaCountValue = 1;

    private long _currentVolume;
    private bool? _currentlyPlaying;
    private bool? _lastPlayValue;
    private string _mediaPlayUrl;
    private bool _mediaPlayerTaskRunning;
    private string _currentMediaUrlValue;
    private long _playMediaVolumeValue = 50;
    private bool _playMediaEnabledValue = true;
    private IReadOnlyList<RadioStation> _radioStations = Array.Empty<RadioStation>();
    private string _currentStation;

    public Guid Id => Context.RuleInstance.ObjId;
    public string Name => Context.RuleInstance.Name;

    /// <summary>playing, as last commanded or reported on the play state input</summary>
    public bool IsPlaying => _currentlyPlaying == true;

    public long CurrentVolume => _currentVolume;

    public SonosControlLogic(ILogicContext context) : base(context)
    {
        _context = context;

        context.Logger.LogInformation($"Starting {context.RuleInstance.ObjId} {context.RuleInstance.Name}");

        //Inputs
        _playPauseTrigger = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayPauseTrigger);
        _playDefaultTrigger = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayDefaultTrigger);
        _playPauseInputState = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PauseTrigger);
        _volume = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.Volume);
        _volumeIncrement = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.VolumeIncrement);
        _volumeDecrement = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.VolumeDecrement);
        _next = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.Next);
        _prev = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.Previous);
        _radioStationInput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.RadioStationInput);
        _mediaUrlInput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayMediaUrl);
        

        //Params
        _volumeOnPlay = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.VolumeOnPlay);
        _radioStation = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.RadioStation);
        _maxVolume = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.MaxVolume);
        _playMediaDuration = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundDuration);
        _playMediaCount = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundCount);


        //Outputs
        _playOutputStatus = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayOutputStatus);
        _pauseOutputStatus = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PauseOutputStatus);
        _volumeOutputStatus = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.VolumeOutputStatus);
        _radioStationOutputValue = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.RadioStationOutputValue);
        _nextOutput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.NextOutput);
        _prevOutput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PreviousOutput);


        _playMediaUrlInput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundUrl);
        _playMediaUrlTrigger = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundTrigger);
        _playMediaUrlOutput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayMediaUrlOutput);
        _playMediaVolume = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundVolume);

        _playMediaUrlAndStartInput = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlayMediaUrlAndStart);
        _playMediaEnabled = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.PlaySoundEnabled);
    }

    protected override void ParameterValueChanged(RuleInterfaceInstance instance, IDispatchable source, object value)
    {
        if (instance.This2RuleInterfaceTemplate == _volumeOnPlay.This2RuleInterfaceTemplate)
        {
            _volumeOnPlayValue = Convert.ToInt64(value);
        }
        if (instance.This2RuleInterfaceTemplate == _radioStation.This2RuleInterfaceTemplate)
        {
            _radioStationValue = Convert.ToString(value);
        }
        if (instance.This2RuleInterfaceTemplate == _maxVolume.This2RuleInterfaceTemplate)
        {
            _maxVolumeValue = Convert.ToInt64(value);
        }

        if (instance.This2RuleInterfaceTemplate == _playMediaDuration.This2RuleInterfaceTemplate)
        {
            // the Text To Speech duration output sends "" (reset) and then the audio length as a TimeSpan
            switch (value)
            {
                case TimeSpan duration:
                    _playMediaDurationValue = (int)Math.Ceiling(duration.TotalMilliseconds);
                    break;
                case null:
                case string s when String.IsNullOrWhiteSpace(s):
                    break;
                default:
                    _playMediaDurationValue = Convert.ToInt32(value);
                    break;
            }
        }
        if (instance.This2RuleInterfaceTemplate == _playMediaCount.This2RuleInterfaceTemplate)
        {
            _playMediaCountValue = Convert.ToInt32(value);
        }

        if (instance.This2RuleInterfaceTemplate == _playMediaVolume.This2RuleInterfaceTemplate)
        {
            _playMediaVolumeValue = Convert.ToInt64(value);
        }

        if (instance.This2RuleInterfaceTemplate == _playMediaEnabled.This2RuleInterfaceTemplate)
        {
            _playMediaEnabledValue = Convert.ToBoolean(value);
        }

        if (instance.This2RuleInterfaceTemplate == SonosControlLogicFactory.RadioStations)
        {
            _radioStations = RadioStation.ParseList(Convert.ToString(value), Context.RadioStations);
        }
        base.ParameterValueChanged(instance, source, value);
    }

    protected override Task<bool> Start(RuleInstance instance, CancellationToken token = default)
    {
        _volumeOnPlayValue = Context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == _volumeOnPlay.This2RuleInterfaceTemplate)!.ValueInteger!.Value;

        _radioStationValue = Context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == _radioStation.This2RuleInterfaceTemplate)!.ValueString;
        
        _maxVolumeValue = Context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == _maxVolume.This2RuleInterfaceTemplate)!.ValueInteger!.Value;

        _playMediaVolumeValue = Context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == _playMediaVolume.This2RuleInterfaceTemplate)!.ValueInteger!.Value;

        // blocks created before the station list have no such parameter
        _radioStations = RadioStation.ParseList(Context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a =>
            a.This2RuleInterfaceTemplate == SonosControlLogicFactory.RadioStations)?.ValueString, Context.RadioStations);

        return base.Start(instance, token);
    }


    protected override IList<ILogicOutputChanged> InputValueChanged(RuleInterfaceInstance instance, IDispatchable source, object value)
    {
        var ret = new List<ILogicOutputChanged>();

        Context.Logger.LogInformation($"Input value changed.... {instance.ObjId} from {source?.Name} ({source?.Id}) with value {value}");

        if (instance.This2RuleInterfaceTemplate == _volume.This2RuleInterfaceTemplate)
        {
            var vol = Math.Clamp(Convert.ToInt64(value), 0, Math.Max(0, _maxVolumeValue));
            if (_currentVolume != vol)
            {
                _currentVolume = vol;
                ret.Add(new LogicOutputChanged(_volumeOutputStatus, _currentVolume));
            }
        }

        if (instance.This2RuleInterfaceTemplate == _playPauseTrigger.This2RuleInterfaceTemplate)
        {
            var play = Convert.ToBoolean(value);

            if (_lastPlayValue == play)
                return ret;

            _lastPlayValue = play;

            if (play)
            {
                ret.Add(new LogicOutputChanged(_playOutputStatus, true));
                ret.Add(new LogicOutputChanged(_pauseOutputStatus, false));
                _currentlyPlaying = true;
            }
            else if (_currentlyPlaying.HasValue)
            {
                ret.Add(new LogicOutputChanged(_playOutputStatus, false));
                ret.Add(new LogicOutputChanged(_pauseOutputStatus, true));
                _currentlyPlaying = false;
            }
        }

        if (instance.This2RuleInterfaceTemplate == _playDefaultTrigger?.This2RuleInterfaceTemplate)
        {
            var play = Convert.ToBoolean(value);

            if(_lastPlayValue == play)
                return ret;

            _lastPlayValue = play;
            if (play)
            {
                _currentVolume = _volumeOnPlayValue;
                _currentlyPlaying = true;
                _currentStation = _radioStationValue;

                ret.Add(new LogicOutputChanged(_radioStationOutputValue, _radioStationValue));
                ret.Add(new LogicOutputChanged(_pauseOutputStatus, false));
                ret.Add(new LogicOutputChanged(_volumeOutputStatus, _currentVolume));
                ret.Add(new LogicOutputChanged(_playOutputStatus, true));

                _ = Task.Run(async () =>
                {
                    await Task.Delay(100);
                    await Context.Dispatcher.DispatchValue(new LogicOutputChanged(_playOutputStatus, true).Instance, true);
                });
            }
            else if (_currentlyPlaying.HasValue && _currentlyPlaying.Value)
            {
                _currentlyPlaying = false;
                ret.Add(new LogicOutputChanged(_pauseOutputStatus, true));
                ret.Add(new LogicOutputChanged(_playOutputStatus, false));
            }
        }
        if (instance.This2RuleInterfaceTemplate == _playPauseInputState.This2RuleInterfaceTemplate)
        {
            _currentlyPlaying = Convert.ToBoolean(value);
        }

        if (instance.This2RuleInterfaceTemplate == _volumeIncrement.This2RuleInterfaceTemplate)
        {
            if (_currentlyPlaying.HasValue && _currentlyPlaying.Value)
            {
                if (_currentVolume + 1 > _maxVolumeValue)
                {
                    return ret;
                }

                _currentVolume++;
                ret.Add(new LogicOutputChanged(_volumeOutputStatus, _currentVolume));
            }
        }

        if (instance.This2RuleInterfaceTemplate == _volumeDecrement.This2RuleInterfaceTemplate)
        {
            if (_currentlyPlaying.HasValue && _currentlyPlaying.Value)
            {
                if (_currentVolume - 1 < 0)
                {
                    return ret;
                }

                _currentVolume--;
                ret.Add(new LogicOutputChanged(_volumeOutputStatus, _currentVolume));
            }
        }
        if (instance.This2RuleInterfaceTemplate == _next.This2RuleInterfaceTemplate)
        {
            Context.Dispatcher.DispatchValue(new LogicOutputChanged(_nextOutput, true).Instance, true);
            Thread.Sleep(100);
            Context.Dispatcher.DispatchValue(new LogicOutputChanged(_nextOutput, false).Instance, false);
        }

        if (instance.This2RuleInterfaceTemplate == _prev.This2RuleInterfaceTemplate)
        {
            Context.Dispatcher.DispatchValue(new LogicOutputChanged(_prevOutput, true).Instance, true);
            Thread.Sleep(100);
            Context.Dispatcher.DispatchValue(new LogicOutputChanged(_prevOutput, false).Instance, false);
        }

        if (instance.This2RuleInterfaceTemplate == _radioStationInput.This2RuleInterfaceTemplate)
        {
            // a trigger (bool, 1/0, empty) sends the configured station; a station id (e.g. from the audio central) or the
            // name of a station of the list (e.g. from the visu) is sent and played
            var station = StationOf(value);
            if (station == null)
            {
                _currentStation = _radioStationValue;
                ret.Add(new LogicOutputChanged(_radioStationOutputValue, _radioStationValue));
            }
            else
            {
                _currentStation = _radioStations.FirstOrDefault(a => string.Equals(a.Name, station, StringComparison.OrdinalIgnoreCase))?.Id ?? station;
                _currentlyPlaying = true;
                _lastPlayValue = true;

                ret.Add(new LogicOutputChanged(_radioStationOutputValue, _currentStation));
                ret.Add(new LogicOutputChanged(_pauseOutputStatus, false));
                ret.Add(new LogicOutputChanged(_playOutputStatus, true));

                // like play default: the player stops when its station changes, play again once it is loaded
                _ = Task.Run(async () =>
                {
                    await Task.Delay(100);
                    await Context.Dispatcher.DispatchValue(new LogicOutputChanged(_playOutputStatus, true).Instance, true);
                });
            }
        }

        if (instance.This2RuleInterfaceTemplate == _playMediaUrlInput.This2RuleInterfaceTemplate)
        {
            _mediaPlayUrl = value != null ? value.ToString() : String.Empty;
            //ret.Add(new LogicOutputChanged(_playMediaUrlOutput, value));
        }
        if (instance.This2RuleInterfaceTemplate == _playMediaUrlTrigger.This2RuleInterfaceTemplate)
        {
            if (_playMediaEnabledValue && !String.IsNullOrEmpty(_mediaPlayUrl) && value is bool && (bool)value)
            {
                StartPlayMediaUrl();
            }
        }
        if (instance.This2RuleInterfaceTemplate == _playMediaUrlAndStartInput.This2RuleInterfaceTemplate)
        {
            _mediaPlayUrl = value != null ? value.ToString() : String.Empty;
            if (_playMediaEnabledValue && !String.IsNullOrEmpty(_mediaPlayUrl))
            {
                StartPlayMediaUrl();
            }
        }

        if (instance.This2RuleInterfaceTemplate == _mediaUrlInput.This2RuleInterfaceTemplate)
        {
            if (!_mediaPlayerTaskRunning)
            {
                _currentMediaUrlValue = value?.ToString();
            }
        }

        if (instance.This2RuleInterfaceTemplate == _playMediaEnabled.This2RuleInterfaceTemplate)
        {
            _playMediaEnabledValue = Convert.ToBoolean(value);
        }

        return ret;
    }

    /// <summary>
    /// The interface values plus the station list and the station played last, for the station buttons of the visu tile
    /// </summary>
    public override object GetDataForVisu()
    {
        var ret = new Dictionary<string, object>();
        if (base.GetDataForVisu() is IDictionary<string, object> baseValues)
        {
            foreach (var pair in baseValues)
            {
                ret[pair.Key] = pair.Value;
            }
        }

        ret["radioStations"] = _radioStations.Select(a => new Dictionary<string, object> { ["name"] = a.Name, ["id"] = a.Id, ["logo"] = a.Logo }).ToList();
        ret["radioStation"] = _currentStation;
        return ret;
    }

    /// <summary>
    /// The station of a value at the radio station input, null for a trigger value
    /// </summary>
    internal static string StationOf(object value)
    {
        if (value is not string text)
        {
            return null;
        }

        text = text.Trim();
        if (text.Length == 0 || bool.TryParse(text, out _) || text == "0" || text == "1")
        {
            return null;
        }

        return text;
    }

    private void StartPlayMediaUrl()
    {
        if (!_mediaPlayerTaskRunning)
        {
            _mediaPlayerTaskRunning = true;
            _ = Task.Run(RunMediaPlayerButtonTask);
        }
    }

    private async Task RunMediaPlayerButtonTask()
    {
        var currentVolume = _currentVolume;
        var currentlyPlaying = _currentlyPlaying;
        // the media that was playing before the sound, not the sound itself
        var currentMedia = _currentMediaUrlValue;

        try
        {
            var count = 0;
            while (true)
            {
                await Context.Dispatcher.DispatchValue(new LogicInterfaceInstanceDispatchable(_volumeOutputStatus), _playMediaVolumeValue);
                await Context.Dispatcher.DispatchValue(new LogicInterfaceInstanceDispatchable(_playMediaUrlOutput),
                    _mediaPlayUrl);

                await Task.Delay(_playMediaDurationValue);
                count++;

                if (count >= _playMediaCountValue)
                {
                    break;
                }
            }

            await Context.Dispatcher.DispatchValue(new LogicInterfaceInstanceDispatchable(_volumeOutputStatus),
                currentVolume);

            if (currentlyPlaying.HasValue && currentlyPlaying.Value && !String.IsNullOrEmpty(currentMedia))
            {
                await Context.Dispatcher.DispatchValue(new LogicInterfaceInstanceDispatchable(_playMediaUrlOutput),
                    currentMedia);
            }
        }
        finally
        {
            _mediaPlayerTaskRunning = false;
        }
    }
}