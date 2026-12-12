<div align="center">
  <img src="https://pan.samyyc.dev/s/VYmMXE" />
  <h2><strong>VIP_FastReload</strong></h2>
  <h3>Fast weapon reload for VIP players.</h3>
</div>

<p align="center">
  <img src="https://img.shields.io/badge/build-passing-brightgreen" alt="Build Status">
  <img src="https://img.shields.io/github/downloads/aga/VIP_FastReload/total" alt="Downloads">
  <img src="https://img.shields.io/github/stars/aga/VIP_FastReload?style=flat&logo=github" alt="Stars">
  <img src="https://img.shields.io/github/license/aga/VIP_FastReload" alt="License">
</p>

## Description

VIP_FastReload is a VIPCore module that accelerates weapon reloads for VIP players. When reloading, the animation playback speed is increased and the reload completes smoothly within the configured duration, drawing ammunition properly from the reserve ammo.

In the VIP menu the perk reads *Faster weapon reload* (translation key `vip.fastreload.description`) or *Reloads in Xs* (translation key `vip.fastreload.description.seconds`).

## Installation

1. Place `VIP_FastReload.dll` in `(swRoot)/plugins/VIP_FastReload/`
2. Add the feature to your `vip_groups.jsonc` configuration (see below)
3. Restart the server or hot-reload the plugin

## VIP Group Configuration

Add the fastreload feature to your `vip_groups.jsonc` file:

```jsonc
{
  "vip_groups": {
    "Groups": {
      "GOLD": {
        "Values": {
          // Custom speed and duration:
          "vip.fastreload": {
            "QuickReloadPlaybackRate": 2.5,
            "QuickReloadSeconds": 0.3
          }
        }
      },
      "SILVER": {
        "Values": {
          // Simple toggle (uses default 2.0x playback rate and 0.5s duration):
          "vip.fastreload": 1
        }
      }
    }
  }
}
```

### Configuration Options

| Value | Description |
|-------|-------------|
| `1` | Feature enabled by default (uses 2.0x playback rate and 0.5s duration) |
| `0` | Feature disabled by default (player can toggle if they have access) |
| `{ "QuickReloadPlaybackRate": 2.0, "QuickReloadSeconds": 0.5 }` | Custom playback speed multiplier and reload completion duration in seconds |

## Building

- Open the project in your preferred .NET IDE (e.g., Visual Studio, Rider, VS Code).
- Build the project. The output DLL and resources will be placed in the `build/` directory.
- The publish process will also create a zip file for easy distribution.

## Publishing

- Use the `dotnet publish -c Release` command to build and package your plugin.
- Distribute the generated zip file or the contents of the `build/publish` directory.
