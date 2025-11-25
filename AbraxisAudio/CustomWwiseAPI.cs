using System.Collections.Generic;
using UnityEngine;

namespace CustomWwiseSoundbanks
{
    /// <summary>
    /// Public API for Custom Wwise Soundbanks system
    /// Provides simple interface for modders to play custom audio, register event replacements,
    /// and configure environment-aware music replacement
    /// </summary>
    public static class CustomWwiseAPI
    {
        /// <summary>
        /// Is the custom soundbanks system ready?
        /// </summary>
        public static bool IsReady => CustomWwiseSoundbanksPlugin.IsReady;

        /// <summary>
        /// Check if a specific bank is loaded
        /// </summary>
        public static bool IsBankLoaded(string bankName)
        {
            return CustomWwiseSoundbanksPlugin.IsBankLoaded(bankName);
        }

        // ===== EVENT PLAYBACK =====

        /// <summary>
        /// Play a custom Wwise event globally (no 3D positioning)
        /// </summary>
        /// <param name="eventName">Name of the event to play</param>
        /// <returns>Playing ID (0 if failed)</returns>
        public static uint PlayEvent(string eventName)
        {
            return PlayEvent(eventName, null);
        }

        /// <summary>
        /// Play a custom Wwise event on a specific GameObject (with 3D positioning)
        /// </summary>
        /// <param name="eventName">Name of the event to play</param>
        /// <param name="gameObject">GameObject to play the sound on (null for global)</param>
        /// <returns>Playing ID (0 if failed)</returns>
        public static uint PlayEvent(string eventName, GameObject gameObject)
        {
            if (string.IsNullOrEmpty(eventName))
            {
                CustomWwiseSoundbanksPlugin.Logger?.LogWarning("Cannot play event with null/empty name");
                return 0;
            }

            // If no GameObject specified, use AudioBankManager's GameObject
            if (gameObject == null && AudioBankManager.HasInstance)
            {
                gameObject = AudioBankManager.Instance.gameObject;
            }

            // Ensure GameObject has AkGameObj component for 3D positioning
            if (gameObject != null && gameObject.GetComponent<AkGameObj>() == null)
            {
                CustomWwiseSoundbanksPlugin.Logger?.LogInfo(
                    $"Attempting to Post Event on object {gameObject.name} ({gameObject.GetType().Name}) without AK Game Object. Adding One");
                gameObject.AddComponent<AkGameObj>();
            }

            // Post the event
            uint playingId = AkSoundEngine.PostEvent(eventName, gameObject);

            if (playingId == 0)
            {
                CustomWwiseSoundbanksPlugin.Logger?.LogWarning(
                    $"Failed to post event '{eventName}' - event may not exist in loaded banks");
            }

            return playingId;
        }

        /// <summary>
        /// Stop a playing event by its playing ID
        /// </summary>
        public static void StopEvent(uint playingId)
        {
            if (playingId != 0)
            {
                AkSoundEngine.StopPlayingID(playingId);
            }
        }

        /// <summary>
        /// Stop all instances of an event
        /// </summary>
        public static void StopEvent(string eventName)
        {
            if (!string.IsNullOrEmpty(eventName))
            {
                AkSoundEngine.StopAll();
            }
        }

        // ===== EVENT REPLACEMENT API =====

        /// <summary>
        /// Register an event replacement by name.
        /// When the game tries to play 'originalEventName', 'customEventName' will play instead.
        /// This is automatically handled by the CustomWwiseSoundbanks plugin - no need for Harmony patches!
        /// </summary>
        /// <param name="originalEventName">Original game event name to replace</param>
        /// <param name="customEventName">Your custom event name to play instead</param>
        /// <example>
        /// // Replace footstep sounds
        /// CustomWwiseAPI.RegisterEventReplacement("BRUTE_PLAY_FOOTSTEP", "Custom_Footstep");
        /// </example>
        public static void RegisterEventReplacement(string originalEventName, string customEventName)
        {
            CustomWwiseSoundbanksPlugin.RegisterEventReplacement(originalEventName, customEventName);
        }

        /// <summary>
        /// Register an event replacement by ID.
        /// When the game tries to play 'originalEventId', 'customEventId' will play instead.
        /// </summary>
        /// <param name="originalEventId">Original game event ID to replace</param>
        /// <param name="customEventId">Your custom event ID to play instead</param>
        public static void RegisterEventReplacement(uint originalEventId, uint customEventId)
        {
            CustomWwiseSoundbanksPlugin.RegisterEventReplacement(originalEventId, customEventId);
        }

        /// <summary>
        /// Remove an event name replacement
        /// </summary>
        public static void UnregisterEventReplacement(string originalEventName)
        {
            CustomWwiseSoundbanksPlugin.UnregisterEventReplacement(originalEventName);
        }

        /// <summary>
        /// Remove an event ID replacement
        /// </summary>
        public static void UnregisterEventReplacement(uint originalEventId)
        {
            CustomWwiseSoundbanksPlugin.UnregisterEventReplacement(originalEventId);
        }

        /// <summary>
        /// Clear all registered event replacements
        /// </summary>
        public static void ClearAllReplacements()
        {
            CustomWwiseSoundbanksPlugin.ClearAllReplacements();
        }

        // ===== MUSIC MANAGEMENT API =====

        /// <summary>
        /// Register a music configuration for environment-aware music replacement.
        /// This allows you to replace game music with your custom music automatically,
        /// with optional filtering by environment and music state.
        /// NO HARMONY PATCHES NEEDED - the system handles everything!
        /// </summary>
        /// <param name="configId">Unique identifier for this music configuration</param>
        /// <param name="bankName">Name of the bank containing your music events</param>
        /// <param name="musicStateEvents">Dictionary mapping MusicState to event names</param>
        /// <param name="allowedEnvironments">
        /// Optional array of environment names where music should play.
        /// Pass null or ["All"] to play in all environments.
        /// Valid environments: Schism, Forest, Foundry, Hellscape, Ice_Cave, Palace, Swamp, Temple, Thunder, End_Space, Report_Window, No_Set
        /// </param>
        /// <example>
        /// // Example 1: Simple music replacement for all environments
        /// var musicEvents = new Dictionary&lt;AudioBankManager.MusicState, string&gt;
        /// {
        ///     { AudioBankManager.MusicState.EXPLORE, "Custom_Music_Explore" },
        ///     { AudioBankManager.MusicState.COMBAT, "Custom_Music_Combat" }
        /// };
        /// CustomWwiseAPI.RegisterMusicConfig("my_music", "custommusic", musicEvents);
        /// CustomWwiseAPI.SetActiveMusicConfig("my_music");
        /// 
        /// // Example 2: Music that only plays in specific environments
        /// var musicEvents = new Dictionary&lt;AudioBankManager.MusicState, string&gt;
        /// {
        ///     { AudioBankManager.MusicState.TITLE, "Custom_Ice_Title" },
        ///     { AudioBankManager.MusicState.EXPLORE, "Custom_Ice_Explore" },
        ///     { AudioBankManager.MusicState.COMBAT, "Custom_Ice_Combat" }
        /// };
        /// CustomWwiseAPI.RegisterMusicConfig("ice_music", "icecavemusic", musicEvents, 
        ///     new[] { "Ice_Cave" });
        /// CustomWwiseAPI.SetActiveMusicConfig("ice_music");
        /// </example>
        public static void RegisterMusicConfig(
            string configId,
            string bankName,
            Dictionary<AudioBankManager.MusicState, string> musicStateEvents,
            string[] allowedEnvironments = null)
        {
            CustomWwiseMusicManager.RegisterMusicConfig(configId, bankName, musicStateEvents, allowedEnvironments);
        }

        /// <summary>
        /// Enable a music configuration (adds to active list).
        /// Multiple configs can be active simultaneously - the system automatically picks the best match
        /// based on environment and priority (most recently enabled = highest priority).
        /// 
        /// Example: Enable both a "swamp-only" config and an "everywhere-else" config, and the system
        /// will automatically use the swamp config in swamps, and the other config everywhere else.
        /// </summary>
        /// <param name="configId">ID of the music config to enable</param>
        public static void EnableMusicConfig(string configId)
        {
            CustomWwiseMusicManager.EnableMusicConfig(configId);
        }

        /// <summary>
        /// Disable a music configuration (removes from active list).
        /// If this was the currently playing config, the system will try other active configs.
        /// </summary>
        /// <param name="configId">ID of the music config to disable</param>
        public static void DisableMusicConfig(string configId)
        {
            CustomWwiseMusicManager.DisableMusicConfig(configId);
        }

        /// <summary>
        /// Disable all music configurations (clears active list).
        /// Game music will resume.
        /// </summary>
        public static void DisableAllMusicConfigs()
        {
            CustomWwiseMusicManager.DisableAllMusicConfigs();
        }

        /// <summary>
        /// Set which music configuration is active (LEGACY method for backwards compatibility).
        /// Now just enables the config. For multiple configs, use EnableMusicConfig() instead.
        /// Pass null to disable all configs.
        /// </summary>
        /// <param name="configId">ID of the music config to activate, or null to disable all</param>
        public static void SetActiveMusicConfig(string configId)
        {
            CustomWwiseMusicManager.SetActiveMusicConfig(configId);
        }

        /// <summary>
        /// Unregister a music configuration
        /// </summary>
        /// <param name="configId">ID of the config to remove</param>
        public static void UnregisterMusicConfig(string configId)
        {
            CustomWwiseMusicManager.UnregisterMusicConfig(configId);
        }

        /// <summary>
        /// Get the ID of the currently playing music configuration.
        /// This is the config that is actively playing music right now.
        /// </summary>
        /// <returns>Config ID, or null if no custom music is playing</returns>
        public static string GetCurrentlyPlayingConfigId()
        {
            return CustomWwiseMusicManager.GetCurrentlyPlayingConfigId();
        }

        /// <summary>
        /// Get all active (enabled) music configuration IDs in priority order.
        /// First in array = highest priority (most recently enabled).
        /// </summary>
        /// <returns>Array of active config IDs</returns>
        public static string[] GetActiveConfigIds()
        {
            return CustomWwiseMusicManager.GetActiveConfigIds();
        }

        /// <summary>
        /// Check if a specific music configuration is currently enabled.
        /// </summary>
        /// <param name="configId">ID of the config to check</param>
        /// <returns>True if enabled, false otherwise</returns>
        public static bool IsConfigEnabled(string configId)
        {
            return CustomWwiseMusicManager.IsConfigEnabled(configId);
        }

        /// <summary>
        /// LEGACY: Get the ID of the currently active music configuration.
        /// NOTE: This now returns the currently PLAYING config, not all active configs.
        /// For multiple configs, use GetActiveConfigIds() or GetCurrentlyPlayingConfigId().
        /// </summary>
        /// <returns>Config ID, or null if no music config is active</returns>
        public static string GetActiveMusicConfigId()
        {
            return CustomWwiseMusicManager.GetCurrentlyPlayingConfigId();
        }

        /// <summary>
        /// Get the current music volume setting from the game (0.0 to 1.0)
        /// Useful if you need to manually control custom audio volume to match game settings.
        /// 
        /// NOTE: If your music events are properly set up in Wwise with the "MusicVolume" RTPC,
        /// they should automatically respect the game's music volume slider without needing this.
        /// </summary>
        public static float GetGameMusicVolume()
        {
            // The game stores music volume in Settings.MusicVolume (0-1 range)
            // and applies it to the "MusicVolume" RTPC (0-100 range)
            if (AudioBankManager.HasInstance)
            {
                try
                {
                    var settingsType = typeof(AudioBankManager).Assembly.GetType("Settings");
                    if (settingsType != null)
                    {
                        var musicVolumeField = settingsType.GetField("MusicVolume",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        if (musicVolumeField != null)
                        {
                            var settingValue = musicVolumeField.GetValue(null);
                            if (settingValue != null)
                            {
                                var valueProperty = settingValue.GetType().GetProperty("Value");
                                if (valueProperty != null)
                                {
                                    return (float)valueProperty.GetValue(settingValue, null);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Fallback to default if reflection fails
                }
            }
            return 1.0f; // Default to full volume if we can't get it
        }

        /// <summary>
        /// Get the current SFX volume setting from the game (0.0 to 1.0)
        /// Useful if you need to manually control custom sound effects volume to match game settings.
        /// 
        /// NOTE: If your SFX events are properly set up in Wwise with the "SFXVolume" RTPC,
        /// they should automatically respect the game's SFX volume slider without needing this.
        /// </summary>
        public static float GetGameSFXVolume()
        {
            // The game stores SFX volume in Settings.SFXVolume (0-1 range)
            // and applies it to the "SFXVolume" RTPC (0-100 range)
            if (AudioBankManager.HasInstance)
            {
                try
                {
                    var settingsType = typeof(AudioBankManager).Assembly.GetType("Settings");
                    if (settingsType != null)
                    {
                        var sfxVolumeField = settingsType.GetField("SFXVolume",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        if (sfxVolumeField != null)
                        {
                            var settingValue = sfxVolumeField.GetValue(null);
                            if (settingValue != null)
                            {
                                var valueProperty = settingValue.GetType().GetProperty("Value");
                                if (valueProperty != null)
                                {
                                    return (float)valueProperty.GetValue(settingValue, null);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Fallback to default if reflection fails
                }
            }
            return 1.0f; // Default to full volume if we can't get it
        }

        // ===== RTPC (Real-Time Parameter Control) =====

        /// <summary>
        /// Set an RTPC value globally
        /// </summary>
        public static void SetRTPCValue(string rtpcName, float value)
        {
            if (AudioBankManager.HasInstance)
            {
                AudioBankManager.Instance.SetRTPCValue(rtpcName, value);
            }
        }

        /// <summary>
        /// Set an RTPC value on a specific GameObject
        /// </summary>
        public static void SetRTPCValue(string rtpcName, float value, GameObject gameObject)
        {
            if (gameObject != null)
            {
                AkSoundEngine.SetRTPCValue(rtpcName, value, gameObject);
            }
        }

        // ===== SWITCHES AND STATES =====

        /// <summary>
        /// Set a Wwise Switch on a GameObject
        /// </summary>
        public static void SetSwitch(string switchGroup, string switchState, GameObject gameObject)
        {
            if (gameObject != null)
            {
                AkSoundEngine.SetSwitch(switchGroup, switchState, gameObject);
            }
        }

        /// <summary>
        /// Set a Wwise State globally
        /// </summary>
        public static void SetState(string stateGroup, string stateValue)
        {
            if (AudioBankManager.HasInstance)
            {
                AudioBankManager.Instance.SetState(stateGroup, stateValue);
            }
        }
    }
}