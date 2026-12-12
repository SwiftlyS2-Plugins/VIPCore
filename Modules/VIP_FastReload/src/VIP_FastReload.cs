using System.Globalization;
using Microsoft.Extensions.Logging;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Events;
using SwiftlyS2.Shared.Players;
using SwiftlyS2.Shared.Plugins;
using SwiftlyS2.Shared.SchemaDefinitions;
using VIPCore.Contract;

namespace VIP_FastReload;

public sealed class FastReloadSettings
{
    public RewardsSettings Rewards { get; set; } = new();
}

public sealed class RewardsSettings
{
    public float QuickReloadPlaybackRate { get; set; } = 2.0f;
    public float QuickReloadSeconds { get; set; } = 0.5f;
}

public sealed class FastReloadConfig
{
    public float QuickReloadPlaybackRate { get; set; } = 2.0f;
    public float QuickReloadSeconds { get; set; } = 0.5f;
    public float Multiplier { get; set; } = 0.0f;
    public float Seconds { get; set; } = 0.0f;

    public float EffectivePlaybackRate =>
        Multiplier > 0 ? Multiplier : (QuickReloadPlaybackRate > 0 ? QuickReloadPlaybackRate : 2.0f);

    public float EffectiveSeconds =>
        Seconds > 0 ? Seconds : (QuickReloadSeconds > 0 ? QuickReloadSeconds : 0.5f);
}

public sealed class RewardState
{
    public bool Enabled { get; set; }
    public float QuickReloadPlaybackRate { get; set; } = 2.0f;
    public float QuickReloadSeconds { get; set; } = 0.5f;

    public long ReloadStartedAt { get; set; }
    public uint? ReloadWeaponHandle { get; set; }
    public CCSWeaponBase? ReloadWeapon { get; set; }
    public float OriginalPlaybackRate { get; set; } = 1.0f;
}

[PluginMetadata(Id = "VIP_FastReload", Version = "1.0.1", Name = "[VIP] FastReload", Author = "aga", Description = "No description.")]
public partial class VIP_FastReload : BasePlugin
{
    private const string FeatureKey = "vip.fastreload";

    private readonly RewardState[] _playerStates = new RewardState[65];
    private readonly FastReloadSettings settings = new();
    private ISwiftlyCore core => Core;

    private IVipCoreApiV1? _vipApi;
    private bool _isFeatureRegistered;

    public VIP_FastReload(ISwiftlyCore core) : base(core)
    {
    }

    public override void ConfigureSharedInterface(IInterfaceManager interfaceManager)
    {
    }

    public override void UseSharedInterface(IInterfaceManager interfaceManager)
    {
        _vipApi = null;
        _isFeatureRegistered = false;

        if (interfaceManager.HasSharedInterface("VIPCore.Api.v1"))
            _vipApi = interfaceManager.GetSharedInterface<IVipCoreApiV1>("VIPCore.Api.v1");

        RegisterVipFeaturesWhenReady();
    }

    public override void Load(bool hotReload)
    {
        for (int i = 0; i < _playerStates.Length; i++)
        {
            _playerStates[i] = new RewardState();
        }

        Core.Event.OnClientConnected += OnClientConnected;
        Core.Event.OnClientDisconnected += OnClientDisconnected;
        Core.Event.OnTick += OnTick;

        RegisterVipFeaturesWhenReady();
    }

    public override void Unload()
    {
        Core.Event.OnClientConnected -= OnClientConnected;
        Core.Event.OnClientDisconnected -= OnClientDisconnected;
        Core.Event.OnTick -= OnTick;

        for (int i = 0; i < _playerStates.Length; i++)
        {
            RestoreReloadPlayback(_playerStates[i]);
        }

        if (_vipApi != null)
        {
            _vipApi.OnCoreReady -= RegisterVipFeatures;
            _vipApi.PlayerLoaded -= OnPlayerLoaded;
            _vipApi.PlayerRemoved -= OnPlayerRemoved;
            if (_isFeatureRegistered)
                _vipApi.UnregisterFeature(FeatureKey);
        }
    }

    private void OnClientConnected(IOnClientConnectedEvent args)
    {
        if (args.PlayerId >= 0 && args.PlayerId < _playerStates.Length)
        {
            var state = _playerStates[args.PlayerId];
            RestoreReloadPlayback(state);
            _playerStates[args.PlayerId] = new RewardState();
        }
    }

    private void OnClientDisconnected(IOnClientDisconnectedEvent args)
    {
        if (args.PlayerId >= 0 && args.PlayerId < _playerStates.Length)
        {
            var state = _playerStates[args.PlayerId];
            RestoreReloadPlayback(state);
            _playerStates[args.PlayerId] = new RewardState();
        }
    }

    private void OnTick()
    {
        for (int i = 0; i < Core.PlayerManager.PlayerCap && i < _playerStates.Length; i++)
        {
            var state = _playerStates[i];
            var player = Core.PlayerManager.GetPlayer(i);
            if (player == null || !player.IsValid || player.IsFakeClient || !state.Enabled)
            {
                if (state.ReloadWeapon != null)
                {
                    RestoreReloadPlayback(state);
                    state.ReloadStartedAt = 0;
                    state.ReloadWeaponHandle = null;
                }
                continue;
            }

            var controller = player.Controller;
            if (controller == null || !controller.IsValid)
            {
                if (state.ReloadWeapon != null)
                {
                    RestoreReloadPlayback(state);
                    state.ReloadStartedAt = 0;
                    state.ReloadWeaponHandle = null;
                }
                continue;
            }

            var pawn = controller.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
            {
                if (state.ReloadWeapon != null)
                {
                    RestoreReloadPlayback(state);
                    state.ReloadStartedAt = 0;
                    state.ReloadWeaponHandle = null;
                }
                continue;
            }

            AdvanceQuickReload(pawn, state);
        }
    }

    private void AdvanceQuickReload(CCSPlayerPawn pawn, RewardState state)
    {
        var weapon = pawn.WeaponServices?.ActiveWeapon.Value;
        if (weapon is not { IsValidEntity: true } || !weapon.As<CCSWeaponBase>().InReload)
        {
            RestoreReloadPlayback(state);
            state.ReloadStartedAt = 0;
            state.ReloadWeaponHandle = null;
            return;
        }
        var handle = weapon.Entity?.EntityHandle.Raw ?? 0;
        if (state.ReloadStartedAt == 0 || !Equals(handle, state.ReloadWeaponHandle))
        {
            RestoreReloadPlayback(state);
            state.ReloadStartedAt = Environment.TickCount64;
            state.ReloadWeaponHandle = handle;
            var gun = weapon.As<CCSWeaponBase>();
            state.ReloadWeapon = gun;
            state.OriginalPlaybackRate = gun.WeaponActionPlaybackRate;
            var playbackRate = state.QuickReloadPlaybackRate > 0 ? state.QuickReloadPlaybackRate : settings.Rewards.QuickReloadPlaybackRate;
            gun.WeaponActionPlaybackRate = playbackRate;
            gun.WeaponActionPlaybackRateUpdated();
            return;
        }
        var reloadSeconds = state.QuickReloadSeconds > 0 ? state.QuickReloadSeconds : settings.Rewards.QuickReloadSeconds;
        if (Environment.TickCount64 - state.ReloadStartedAt < reloadSeconds * 1000) return;
        var data = weapon.PlayerWeaponVData;
        var maxClip = data.MaxClip1 > 0 ? data.MaxClip1 : data.DefaultClip1;
        if (data.IsValid && maxClip > 0)
        {
            int needed = Math.Max(0, maxClip - weapon.Clip1);
            int transfer = Math.Min(needed, Math.Max(0, weapon.ReserveAmmo[0]));
            if (transfer > 0)
            {
                weapon.Clip1 += transfer;
                weapon.Clip1Updated();
                weapon.ReserveAmmo[0] -= transfer;
                weapon.ReserveAmmoUpdated();
            }
        }
        weapon.As<CCSWeaponBase>().InReload = false;
        weapon.As<CCSWeaponBase>().InReloadUpdated();
        weapon.NextPrimaryAttackTick.Value = core.Engine.GlobalVars.TickCount;
        weapon.NextPrimaryAttackTickUpdated();
        RestoreReloadPlayback(state);
        state.ReloadStartedAt = 0;
        state.ReloadWeaponHandle = null;
    }

    private static void RestoreReloadPlayback(RewardState state)
    {
        if (state.ReloadWeapon is { IsValidEntity: true } gun)
        {
            gun.WeaponActionPlaybackRate = state.OriginalPlaybackRate;
            gun.WeaponActionPlaybackRateUpdated();
        }
        state.ReloadWeapon = null;
    }

    private void RegisterVipFeaturesWhenReady()
    {
        if (_vipApi == null) return;

        if (_vipApi.IsCoreReady())
            RegisterVipFeatures();
        else
            _vipApi.OnCoreReady += RegisterVipFeatures;
    }

    private void RegisterVipFeatures()
    {
        if (_vipApi == null || _isFeatureRegistered) return;

        _vipApi.RegisterFeature(FeatureKey, FeatureType.Toggle, (player, featureState) =>
        {
            Core.Scheduler.NextTick(() =>
            {
                if (player.PlayerID >= 0 && player.PlayerID < _playerStates.Length)
                {
                    var state = _playerStates[player.PlayerID];
                    state.Enabled = featureState == FeatureState.Enabled;
                    if (!state.Enabled)
                    {
                        RestoreReloadPlayback(state);
                        state.ReloadStartedAt = 0;
                        state.ReloadWeaponHandle = null;
                    }
                }
            });
        },
        displayNameResolver: p => Core.Translation.GetPlayerLocalizer(p)["vip.fastreload"]);
        _vipApi.DescribeFeature(FeatureKey, Describe);

        _isFeatureRegistered = true;

        _vipApi.PlayerLoaded += OnPlayerLoaded;
        _vipApi.PlayerRemoved += OnPlayerRemoved;

        for (var i = 0; i < Core.PlayerManager.PlayerCap && i < _playerStates.Length; i++)
        {
            var existing = Core.PlayerManager.GetPlayer(i);
            if (existing == null || !existing.IsValid || existing.IsFakeClient) continue;
            UpdatePlayerState(existing);
        }
    }

    private string? Describe(IPlayer player)
    {
        try
        {
            var localizer = Core.Translation.GetPlayerLocalizer(player);
            if (player.PlayerID >= 0 && player.PlayerID < _playerStates.Length)
            {
                var state = _playerStates[player.PlayerID];
                if (state.QuickReloadSeconds > 0)
                {
                    var desc = localizer["vip.fastreload.description.seconds", state.QuickReloadSeconds.ToString("0.##", CultureInfo.InvariantCulture)];
                    if (!string.IsNullOrEmpty(desc) && !desc.StartsWith("vip.fastreload"))
                        return desc;
                }
            }
            return localizer["vip.fastreload.description"];
        }
        catch
        {
            return null;
        }
    }

    private void OnPlayerLoaded(IPlayer player, string group)
    {
        if (_vipApi == null) return;
        if (player.PlayerID >= 0 && player.PlayerID < _playerStates.Length)
        {
            UpdatePlayerState(player);
        }
    }

    private void OnPlayerRemoved(IPlayer player, string group)
    {
        if (player.PlayerID >= 0 && player.PlayerID < _playerStates.Length)
        {
            var state = _playerStates[player.PlayerID];
            RestoreReloadPlayback(state);
            _playerStates[player.PlayerID] = new RewardState();
        }
    }

    private void UpdatePlayerState(IPlayer player)
    {
        if (_vipApi == null || player.PlayerID < 0 || player.PlayerID >= _playerStates.Length) return;

        var state = _playerStates[player.PlayerID];
        state.Enabled = _vipApi.GetPlayerFeatureState(player, FeatureKey) == FeatureState.Enabled;

        try
        {
            var config = _vipApi.GetFeatureValue<FastReloadConfig>(player, FeatureKey);
            if (config != null)
            {
                state.QuickReloadPlaybackRate = config.EffectivePlaybackRate;
                state.QuickReloadSeconds = config.EffectiveSeconds;
            }
            else
            {
                state.QuickReloadPlaybackRate = settings.Rewards.QuickReloadPlaybackRate;
                state.QuickReloadSeconds = settings.Rewards.QuickReloadSeconds;
            }
        }
        catch
        {
            state.QuickReloadPlaybackRate = settings.Rewards.QuickReloadPlaybackRate;
            state.QuickReloadSeconds = settings.Rewards.QuickReloadSeconds;
        }
    }
}
