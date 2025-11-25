using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CustomWwiseSoundbanks
{
    [BepInPlugin(PLUGIN_GUID, PLUGIN_NAME, PLUGIN_VERSION)]
    public class CustomWwiseSoundbanksPlugin : BaseUnityPlugin
    {
        public const string PLUGIN_GUID = "cuttothechase.necropolis.abraxisaudio";
        public const string PLUGIN_NAME = "Abraxis Audio";
        public const string PLUGIN_VERSION = "1.0.0";

        internal static new ManualLogSource Logger;
        internal static CustomWwiseSoundbanksPlugin Instance;

        // Event replacement system
        private static Dictionary<string, string> eventNameReplacements = new Dictionary<string, string>();
        private static Dictionary<uint, uint> eventIdReplacements = new Dictionary<uint, uint>();

        // Track loaded banks
        private static HashSet<string> loadedCustomBanks = new HashSet<string>();
        private static bool isReady = false;

        // Keep GC handles alive so Wwise can access the bank data
        private static List<System.Runtime.InteropServices.GCHandle> bankHandles = new List<System.Runtime.InteropServices.GCHandle>();

        private ConfigEntry<bool> _enableDebugLogging;

        private void Awake()
        {
            Logger = base.Logger;
            Instance = this;

            // Configuration
            _enableDebugLogging = Config.Bind("General", "EnableDebugLogging", true,
                "Enable detailed logging for custom soundbanks");

            // Initialize music manager
            CustomWwiseMusicManager.Initialize(Logger, _enableDebugLogging);

            // Apply Harmony patches
            var harmony = new Harmony(PLUGIN_GUID);
            harmony.PatchAll();

            Logger.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded!");
            Logger.LogInfo("Event replacement system enabled - modders can now register event replacements via CustomWwiseAPI");
            Logger.LogInfo("Music management system enabled - modders can configure environment-aware music via CustomWwiseAPI");
            Logger.LogInfo("Will scan all plugin directories for .bnk files");

            StartCoroutine(InitializeWhenReady());
        }

        private IEnumerator InitializeWhenReady()
        {
            // Wait for AudioBankManager to be ready
            while (!AudioBankManager.HasInstance || !AkInitializer.HasInstance)
            {
                yield return new WaitForSeconds(0.5f);
            }

            yield return new WaitForSeconds(1f); // Give game banks time to load

            Logger.LogInfo("AudioBankManager ready, scanning for custom soundbanks...");

            // Scan and load custom banks
            ScanAndLoadCustomBanks();

            isReady = true;
            Logger.LogInfo("Custom Wwise Soundbanks system ready!");
        }

        private void ScanAndLoadCustomBanks()
        {
            // Get the BepInEx/plugins directory
            string pluginsPath = Paths.PluginPath;

            Logger.LogInfo($"Scanning for custom banks in all plugin directories under: {pluginsPath}");

            if (!Directory.Exists(pluginsPath))
            {
                Logger.LogError($"Plugins directory doesn't exist: {pluginsPath}");
                return;
            }

            // Scan all subdirectories in plugins folder (each plugin's folder)
            string[] pluginDirs = Directory.GetDirectories(pluginsPath);
            Logger.LogInfo($"Found {pluginDirs.Length} plugin directory(ies) to scan");

            foreach (string pluginDir in pluginDirs)
            {
                string dirName = Path.GetFileName(pluginDir);
                Logger.LogInfo($"Scanning plugin directory: {dirName}");
                ScanDirectoryForBanks(pluginDir);
            }

            // Also scan root plugins folder for any loose .bnk files
            Logger.LogInfo($"Scanning root plugins folder: {pluginsPath}");
            string[] rootBankFiles = Directory.GetFiles(pluginsPath, "*.bnk");
            Logger.LogInfo($"Found {rootBankFiles.Length} .bnk file(s) in root plugins folder");

            foreach (string bankPath in rootBankFiles)
            {
                string bankName = Path.GetFileNameWithoutExtension(bankPath);

                // Skip Init.bnk
                if (bankName.Equals("Init", StringComparison.OrdinalIgnoreCase))
                {
                    Logger.LogInfo($"Skipping Init.bnk in root folder");
                    continue;
                }

                Logger.LogInfo($"Processing root bank file: {bankPath}");
                LoadCustomBank(bankName, bankPath);
            }

            Logger.LogInfo($"Scan complete! Loaded {loadedCustomBanks.Count} custom soundbank(s) total");
        }

        private void ScanDirectoryForBanks(string directory)
        {
            try
            {
                Logger.LogInfo($"Scanning directory: {directory}");

                // Load banks in current directory
                string[] bankFiles = Directory.GetFiles(directory, "*.bnk");

                Logger.LogInfo($"Found {bankFiles.Length} .bnk file(s) in {directory}");

                foreach (string bankPath in bankFiles)
                {
                    string bankName = Path.GetFileNameWithoutExtension(bankPath);

                    Logger.LogInfo($"Processing bank file: {bankPath}");

                    // Skip Init.bnk
                    if (bankName.Equals("Init", StringComparison.OrdinalIgnoreCase))
                    {
                        Logger.LogInfo($"Skipping Init.bnk");
                        continue;
                    }

                    LoadCustomBank(bankName, bankPath);
                }

                // Recursively scan subdirectories
                string[] subDirs = Directory.GetDirectories(directory);
                Logger.LogInfo($"Found {subDirs.Length} subdirectory(ies)");

                foreach (string subDir in subDirs)
                {
                    ScanDirectoryForBanks(subDir);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error scanning directory {directory}: {ex.Message}");
                Logger.LogError($"Stack trace: {ex.StackTrace}");
            }
        }

        private void LoadCustomBank(string bankName, string bankPath)
        {
            try
            {
                Logger.LogInfo($"Attempting to load bank: {bankName} from path: {bankPath}");

                if (loadedCustomBanks.Contains(bankName))
                {
                    Logger.LogWarning($"Bank '{bankName}' already loaded, skipping duplicate");
                    return;
                }

                // Check if file exists
                if (!File.Exists(bankPath))
                {
                    Logger.LogError($"Bank file does not exist: {bankPath}");
                    return;
                }

                // Read bank file into memory
                byte[] bankData = File.ReadAllBytes(bankPath);
                Logger.LogInfo($"Read {bankData.Length} bytes from bank file");

                // Load bank from memory
                uint bankId = AkSoundEngine.AK_INVALID_BANK_ID;

                // Pin the byte array so it doesn't get moved by GC
                var handle = System.Runtime.InteropServices.GCHandle.Alloc(bankData, System.Runtime.InteropServices.GCHandleType.Pinned);

                try
                {
                    System.IntPtr pData = handle.AddrOfPinnedObject();
                    AKRESULT result = AkSoundEngine.LoadBank(pData, (uint)bankData.Length, out bankId);

                    Logger.LogInfo($"LoadBank (from memory) result for '{bankName}': {result}, BankID: {bankId}");

                    if (result == AKRESULT.AK_Success)
                    {
                        loadedCustomBanks.Add(bankName);
                        // Keep the handle alive! Wwise needs this memory
                        bankHandles.Add(handle);
                        Logger.LogInfo($"✓ Loaded custom soundbank: {bankName} (ID: {bankId})");
                    }
                    else if (result == AKRESULT.AK_BankAlreadyLoaded)
                    {
                        loadedCustomBanks.Add(bankName);
                        handle.Free(); // Can free if already loaded
                        Logger.LogInfo($"Bank '{bankName}' was already loaded");
                    }
                    else
                    {
                        handle.Free(); // Can free on failure
                        Logger.LogError($"✗ Failed to load bank '{bankName}': {result}");
                    }
                }
                finally
                {
                    // Don't put handle.Free() here - we need to keep successful banks pinned!
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Exception loading bank '{bankName}': {ex.Message}");
                Logger.LogError($"Stack trace: {ex.StackTrace}");
            }
        }

        // ===== EVENT REPLACEMENT API =====

        /// <summary>
        /// Register an event name replacement. When game tries to play originalEventName, customEventName will play instead.
        /// </summary>
        public static void RegisterEventReplacement(string originalEventName, string customEventName)
        {
            if (string.IsNullOrEmpty(originalEventName) || string.IsNullOrEmpty(customEventName))
            {
                Logger.LogWarning("Cannot register event replacement with null/empty names");
                return;
            }

            if (eventNameReplacements.ContainsKey(originalEventName))
            {
                Logger.LogWarning($"Event replacement for '{originalEventName}' already exists, overwriting");
                eventNameReplacements[originalEventName] = customEventName;
            }
            else
            {
                eventNameReplacements.Add(originalEventName, customEventName);
            }

            Logger.LogInfo($"Registered event replacement: '{originalEventName}' → '{customEventName}'");
        }

        /// <summary>
        /// Register an event ID replacement. When game tries to play originalEventId, customEventId will play instead.
        /// </summary>
        public static void RegisterEventReplacement(uint originalEventId, uint customEventId)
        {
            if (eventIdReplacements.ContainsKey(originalEventId))
            {
                Logger.LogWarning($"Event replacement for ID {originalEventId} already exists, overwriting");
                eventIdReplacements[originalEventId] = customEventId;
            }
            else
            {
                eventIdReplacements.Add(originalEventId, customEventId);
            }

            Logger.LogInfo($"Registered event replacement: {originalEventId} → {customEventId}");
        }

        /// <summary>
        /// Remove an event name replacement
        /// </summary>
        public static void UnregisterEventReplacement(string originalEventName)
        {
            if (eventNameReplacements.Remove(originalEventName))
            {
                Logger.LogInfo($"Removed event replacement for '{originalEventName}'");
            }
        }

        /// <summary>
        /// Remove an event ID replacement
        /// </summary>
        public static void UnregisterEventReplacement(uint originalEventId)
        {
            if (eventIdReplacements.Remove(originalEventId))
            {
                Logger.LogInfo($"Removed event replacement for ID {originalEventId}");
            }
        }

        /// <summary>
        /// Clear all event replacements
        /// </summary>
        public static void ClearAllReplacements()
        {
            eventNameReplacements.Clear();
            eventIdReplacements.Clear();
            Logger.LogInfo("Cleared all event replacements");
        }

        // ===== HARMONY PATCHES FOR EVENT REPLACEMENT =====

        // Patch AudioBankManager.PostEvent (string overload)
        [HarmonyPatch(typeof(AudioBankManager), "PostEvent", new[] { typeof(string), typeof(GameObject) })]
        public class PostEventStringPatch
        {
            static bool Prefix(ref string eventName, GameObject sourceObject)
            {
                // Always log to see if patch is being called
                if (Logger != null && Instance != null && Instance._enableDebugLogging.Value)
                {
                    Logger.LogInfo($"[PATCH] PostEvent called with: '{eventName}'");
                }

                if (eventNameReplacements.TryGetValue(eventName, out string replacement))
                {
                    Logger.LogInfo($"[REPLACE] Replacing event: '{eventName}' → '{replacement}'");
                    eventName = replacement;
                }

                return true; // Continue with (possibly modified) eventName
            }
        }

        // Patch AudioBankManager.PostEvent (uint overload)
        [HarmonyPatch(typeof(AudioBankManager), "PostEvent", new[] { typeof(uint), typeof(GameObject) })]
        public class PostEventUintPatch
        {
            // Cache: Original Event ID -> Replacement Event ID
            private static Dictionary<uint, uint> _computedIdReplacements = new Dictionary<uint, uint>();

            static bool Prefix(ref uint eventId, GameObject sourceObject)
            {
                // Check cached ID replacements first (for performance)
                if (_computedIdReplacements.TryGetValue(eventId, out uint cachedReplacement))
                {
                    Logger.LogInfo($"[REPLACE] Replacing event ID: {eventId} → {cachedReplacement}");
                    eventId = cachedReplacement;
                    return true;
                }

                // Check if this ID maps to any of our registered event name replacements
                foreach (var kvp in eventNameReplacements)
                {
                    // Compute the ID for the original event name
                    uint originalEventId = AkUtilities.ShortIDGenerator.Compute(kvp.Key);

                    if (eventId == originalEventId)
                    {
                        // Found a match! Compute the ID for the replacement event
                        uint replacementEventId = AkUtilities.ShortIDGenerator.Compute(kvp.Value);

                        // Cache it for next time
                        _computedIdReplacements[originalEventId] = replacementEventId;

                        Logger.LogInfo($"[REPLACE] Replacing event: '{kvp.Key}' (ID: {originalEventId}) → '{kvp.Value}' (ID: {replacementEventId})");

                        eventId = replacementEventId;
                        return true;
                    }
                }

                // Also check direct uint->uint replacements
                if (eventIdReplacements.TryGetValue(eventId, out uint directReplacement))
                {
                    Logger.LogInfo($"[REPLACE] Replacing event ID: {eventId} → {directReplacement}");
                    eventId = directReplacement;
                }

                return true;
            }
        }

        // ===== HARMONY PATCHES FOR MUSIC MANAGEMENT =====

        [HarmonyPatch(typeof(AudioBankManager), "SetMusicState")]
        public class SetMusicStatePatch
        {
            static bool Prefix(AudioBankManager.MusicState nextMusicState)
            {
                bool shouldLetGameHandle = CustomWwiseMusicManager.HandleMusicStateChange(nextMusicState);

                // If true, let the original method run
                // If false, skip the original method (we're handling it)
                return shouldLetGameHandle;
            }
        }

        [HarmonyPatch(typeof(AudioBankManager), "SetEnvironmentState")]
        public class SetEnvironmentStatePatch
        {
            static void Postfix(AudioState_EnvironmentSet next)
            {
                CustomWwiseMusicManager.HandleEnvironmentChange(next);
            }
        }

        // ===== PUBLIC API PROPERTIES =====

        public static bool IsReady => isReady;

        public static bool IsBankLoaded(string bankName)
        {
            return loadedCustomBanks.Contains(bankName);
        }

        public static IEnumerable<string> GetLoadedBanks()
        {
            return loadedCustomBanks.AsEnumerable();
        }
    }

    /// <summary>
    /// Internal music management system that handles environment-aware music replacement
    /// </summary>
    internal static class CustomWwiseMusicManager
    {
        private static ManualLogSource Logger;
        private static ConfigEntry<bool> _enableDebugLogging;

        // Music configuration storage
        private class MusicConfig
        {
            public string BankName;
            public Dictionary<AudioBankManager.MusicState, string> MusicStateEvents;
            public HashSet<AudioState_EnvironmentSet> AllowedEnvironments;
            public bool EnabledForAllEnvironments;

            public MusicConfig()
            {
                MusicStateEvents = new Dictionary<AudioBankManager.MusicState, string>();
                AllowedEnvironments = new HashSet<AudioState_EnvironmentSet>();
                EnabledForAllEnvironments = false;
            }
        }

        private static Dictionary<string, MusicConfig> musicConfigs = new Dictionary<string, MusicConfig>();
        private static List<string> activeConfigIds = new List<string>(); // Ordered by priority (first = highest)
        private static uint currentMusicPlayingId = 0;
        private static string currentPlayingConfigId = null; // Which config is currently playing
        private static AudioBankManager.MusicState currentMusicState = AudioBankManager.MusicState.QUIET;
        private static AudioBankManager.MusicState? pendingMusicStateForFirstActivation = null;

        public static void Initialize(ManualLogSource logger, ConfigEntry<bool> enableDebugLogging)
        {
            Logger = logger;
            _enableDebugLogging = enableDebugLogging;
        }

        /// <summary>
        /// Register a music configuration
        /// </summary>
        public static void RegisterMusicConfig(
            string configId,
            string bankName,
            Dictionary<AudioBankManager.MusicState, string> musicStateEvents,
            string[] allowedEnvironments = null)
        {
            if (string.IsNullOrEmpty(configId))
            {
                Logger?.LogWarning("Cannot register music config with null/empty ID");
                return;
            }

            var config = new MusicConfig
            {
                BankName = bankName,
                MusicStateEvents = musicStateEvents ?? new Dictionary<AudioBankManager.MusicState, string>()
            };

            // Parse environment filter
            if (allowedEnvironments == null || allowedEnvironments.Length == 0 ||
                (allowedEnvironments.Length == 1 && allowedEnvironments[0].Equals("All", StringComparison.OrdinalIgnoreCase)))
            {
                config.EnabledForAllEnvironments = true;
            }
            else
            {
                foreach (string envName in allowedEnvironments)
                {
                    try
                    {
                        AudioState_EnvironmentSet envValue = (AudioState_EnvironmentSet)Enum.Parse(typeof(AudioState_EnvironmentSet), envName, true);
                        config.AllowedEnvironments.Add(envValue);
                    }
                    catch (ArgumentException)
                    {
                        Logger?.LogWarning($"Unknown environment name: {envName}");
                    }
                }
            }

            if (musicConfigs.ContainsKey(configId))
            {
                Logger?.LogWarning($"Music config '{configId}' already exists, overwriting");
            }

            musicConfigs[configId] = config;
            Logger?.LogInfo($"Registered music config '{configId}' for bank '{bankName}' " +
                           $"({(config.EnabledForAllEnvironments ? "all environments" : $"{config.AllowedEnvironments.Count} specific environments")})");
        }

        /// <summary>
        /// Enable a music configuration (adds to active list)
        /// Multiple configs can be active simultaneously - priority is determined by enable order (last enabled = highest priority)
        /// </summary>
        public static void EnableMusicConfig(string configId)
        {
            if (string.IsNullOrEmpty(configId))
            {
                Logger?.LogWarning("Cannot enable music config with null/empty ID");
                return;
            }

            if (!musicConfigs.ContainsKey(configId))
            {
                Logger?.LogWarning($"Music config '{configId}' not found");
                return;
            }

            // Remove if already in list (we'll re-add at highest priority)
            activeConfigIds.Remove(configId);

            // Add to front of list (highest priority)
            activeConfigIds.Insert(0, configId);

            Logger?.LogInfo($"Enabled music config '{configId}' (now have {activeConfigIds.Count} active config(s))");

            // If there was a pending music state from before any config was active, handle it now
            if (pendingMusicStateForFirstActivation.HasValue && activeConfigIds.Count == 1)
            {
                Logger?.LogInfo($"[MUSIC] Processing music state from before activation: {pendingMusicStateForFirstActivation.Value}");
                AudioBankManager.MusicState pending = pendingMusicStateForFirstActivation.Value;
                pendingMusicStateForFirstActivation = null;

                // Stop any game music that might be playing
                if (AudioBankManager.HasInstance)
                {
                    AkSoundEngine.StopAll(AudioBankManager.Instance.gameObject);
                    Logger?.LogInfo($"[MUSIC] Stopped any game music to prepare for custom music");
                }

                // Try to play with the newly enabled config
                HandleMusicStateChange(pending);
            }
        }

        /// <summary>
        /// Disable a music configuration (removes from active list)
        /// </summary>
        public static void DisableMusicConfig(string configId)
        {
            if (string.IsNullOrEmpty(configId))
            {
                Logger?.LogWarning("Cannot disable music config with null/empty ID");
                return;
            }

            bool wasActive = activeConfigIds.Remove(configId);

            if (wasActive)
            {
                Logger?.LogInfo($"Disabled music config '{configId}' (now have {activeConfigIds.Count} active config(s))");

                // If this was the currently playing config, stop it and try next config
                if (currentPlayingConfigId == configId && currentMusicPlayingId != 0)
                {
                    StopCurrentMusic();
                    currentPlayingConfigId = null;
                    currentMusicState = AudioBankManager.MusicState.QUIET;

                    // Try to play with remaining configs
                    if (activeConfigIds.Count > 0)
                    {
                        // Re-trigger current music state to find new config
                        HandleMusicStateChange(currentMusicState);
                    }
                }
            }
        }

        /// <summary>
        /// Disable all music configurations
        /// </summary>
        public static void DisableAllMusicConfigs()
        {
            if (activeConfigIds.Count > 0)
            {
                StopCurrentMusic();
                activeConfigIds.Clear();
                currentPlayingConfigId = null;
                currentMusicState = AudioBankManager.MusicState.QUIET;
                Logger?.LogInfo("Disabled all music configs");
            }
        }

        /// <summary>
        /// LEGACY: Set active music config (for backwards compatibility)
        /// Now just enables the config (adding to active list)
        /// </summary>
        public static void SetActiveMusicConfig(string configId)
        {
            if (string.IsNullOrEmpty(configId))
            {
                DisableAllMusicConfigs();
            }
            else
            {
                EnableMusicConfig(configId);
            }
        }

        /// <summary>
        /// Unregister a music configuration
        /// </summary>
        public static void UnregisterMusicConfig(string configId)
        {
            // Disable the config if it's currently enabled
            if (activeConfigIds.Contains(configId))
            {
                DisableMusicConfig(configId);
            }

            if (musicConfigs.Remove(configId))
            {
                Logger?.LogInfo($"Unregistered music config '{configId}'");
            }
        }

        /// <summary>
        /// Get current environment
        /// </summary>
        private static AudioState_EnvironmentSet GetCurrentEnvironment()
        {
            if (!AudioBankManager.HasInstance)
                return AudioState_EnvironmentSet.No_Set;

            var fieldInfo = typeof(AudioBankManager).GetField("currentEnvironmentSet",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            if (fieldInfo != null)
            {
                return (AudioState_EnvironmentSet)fieldInfo.GetValue(AudioBankManager.Instance);
            }

            return AudioState_EnvironmentSet.No_Set;
        }

        /// <summary>
        /// Check if a specific config should play in current environment
        /// </summary>
        private static bool ShouldConfigPlayInCurrentEnvironment(MusicConfig config)
        {
            if (config.EnabledForAllEnvironments)
                return true;

            var currentEnv = GetCurrentEnvironment();
            return config.AllowedEnvironments.Contains(currentEnv);
        }

        /// <summary>
        /// Stop currently playing custom music
        /// </summary>
        private static void StopCurrentMusic()
        {
            if (currentMusicPlayingId != 0)
            {
                AkSoundEngine.StopPlayingID(currentMusicPlayingId);
                currentMusicPlayingId = 0;
            }
        }

        /// <summary>
        /// Handle music state changes (called by Harmony patch)
        /// Iterates through active configs by priority to find the best match for current environment and state
        /// </summary>
        public static bool HandleMusicStateChange(AudioBankManager.MusicState nextMusicState)
        {
            // Debug logging to see all calls
            if (Logger != null && _enableDebugLogging != null && _enableDebugLogging.Value)
            {
                Logger?.LogInfo($"[MUSIC PATCH] SetMusicState called: {nextMusicState}, Active Configs: {activeConfigIds.Count}");
            }

            // If no active configs yet, decide whether to block or allow
            if (activeConfigIds.Count == 0)
            {
                // Save the first music state we see for when a config gets activated
                if (!pendingMusicStateForFirstActivation.HasValue)
                {
                    pendingMusicStateForFirstActivation = nextMusicState;
                    if (Logger != null && _enableDebugLogging != null && _enableDebugLogging.Value)
                    {
                        Logger?.LogInfo($"[MUSIC PATCH] No active configs yet - queuing state '{nextMusicState}' and blocking game music");
                    }
                    // Block the first call - a config might be enabled soon
                    return false;
                }
                else
                {
                    // We already have a pending state and still no configs enabled
                    // At this point, let game music through (mods probably aren't using music system)
                    if (Logger != null && _enableDebugLogging != null && _enableDebugLogging.Value)
                    {
                        Logger?.LogInfo($"[MUSIC PATCH] Still no active configs - allowing game music for '{nextMusicState}'");
                    }
                    return true;
                }
            }

            // Check if we're already in this state and playing music - don't restart!
            if (nextMusicState == currentMusicState && currentMusicPlayingId != 0)
            {
                if (_enableDebugLogging.Value)
                {
                    Logger?.LogInfo($"[MUSIC] Already playing music for state '{nextMusicState}' - ignoring duplicate call");
                }
                return false; // Already playing, block game from changing it
            }

            // Try each active config in priority order (first = highest priority)
            var currentEnv = GetCurrentEnvironment();

            foreach (string configId in activeConfigIds)
            {
                if (!musicConfigs.TryGetValue(configId, out var config))
                    continue;

                // Check if bank is loaded
                if (!CustomWwiseSoundbanksPlugin.IsBankLoaded(config.BankName))
                    continue;

                // Check if this config applies to current environment
                if (!ShouldConfigPlayInCurrentEnvironment(config))
                    continue;

                // Check if this config has an event for this music state
                if (!config.MusicStateEvents.TryGetValue(nextMusicState, out string eventName))
                    continue;

                // Found a matching config! Stop any current music and play this one
                StopCurrentMusic();
                currentMusicState = nextMusicState;
                currentPlayingConfigId = configId;

                // Play the event
                if (!string.IsNullOrEmpty(eventName))
                {
                    GameObject targetObject = AudioBankManager.HasInstance ?
                        AudioBankManager.Instance.gameObject : null;

                    currentMusicPlayingId = AkSoundEngine.PostEvent(eventName, targetObject);

                    if (_enableDebugLogging.Value)
                    {
                        Logger?.LogInfo($"[MUSIC] Playing '{eventName}' from config '{configId}' for state '{nextMusicState}' " +
                                      $"(Environment: {currentEnv}, Playing ID: {currentMusicPlayingId})");
                    }
                }

                // Found and played - block game music
                return false;
            }

            // No active config matched - check if we need to stop current music
            if (currentMusicPlayingId != 0)
            {
                StopCurrentMusic();
                currentPlayingConfigId = null;
                currentMusicState = AudioBankManager.MusicState.QUIET;

                if (_enableDebugLogging.Value)
                {
                    Logger?.LogInfo($"[MUSIC] No active config matches environment '{currentEnv}' - stopping custom music");
                }
            }

            // Let game handle the music
            currentMusicState = nextMusicState;
            return true;
        }

        /// <summary>
        /// Handle environment changes (called by Harmony patch)
        /// Re-evaluates which config should play in the new environment
        /// </summary>
        public static void HandleEnvironmentChange(AudioState_EnvironmentSet newEnvironment)
        {
            // Only care if we have active configs
            if (activeConfigIds.Count == 0)
                return;

            if (_enableDebugLogging.Value)
            {
                Logger?.LogInfo($"[MUSIC] Environment changed to '{newEnvironment}'");
            }

            // If we have music playing, check if it's still valid in new environment
            if (currentMusicPlayingId != 0 && currentPlayingConfigId != null)
            {
                if (musicConfigs.TryGetValue(currentPlayingConfigId, out var currentConfig))
                {
                    if (!ShouldConfigPlayInCurrentEnvironment(currentConfig))
                    {
                        // Current config no longer valid - stop and try to find new one
                        StopCurrentMusic();
                        currentPlayingConfigId = null;

                        if (_enableDebugLogging.Value)
                        {
                            Logger?.LogInfo($"[MUSIC] Current config '{currentPlayingConfigId}' not valid in '{newEnvironment}' - checking other configs");
                        }

                        // Try to play with other active configs
                        HandleMusicStateChange(currentMusicState);
                        return;
                    }
                    else
                    {
                        if (_enableDebugLogging.Value)
                        {
                            Logger?.LogInfo($"[MUSIC] Current config still valid in '{newEnvironment}' - keeping music");
                        }
                        return;
                    }
                }
            }

            // No music playing - try to start music for new environment
            HandleMusicStateChange(currentMusicState);
        }

        /// <summary>
        /// Get the ID of the currently playing music configuration
        /// </summary>
        public static string GetCurrentlyPlayingConfigId()
        {
            return currentPlayingConfigId;
        }

        /// <summary>
        /// Get all active music configuration IDs (in priority order)
        /// </summary>
        public static string[] GetActiveConfigIds()
        {
            return activeConfigIds.ToArray();
        }

        /// <summary>
        /// Check if a specific config is enabled
        /// </summary>
        public static bool IsConfigEnabled(string configId)
        {
            return activeConfigIds.Contains(configId);
        }
    }
}