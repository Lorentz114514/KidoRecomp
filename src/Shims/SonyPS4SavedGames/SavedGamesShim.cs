using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Sony.PS4.SavedGame
{
    public class Main
    {
        public static event Messages.EventHandler OnLog;
        public static event Messages.EventHandler OnLogWarning;
        public static event Messages.EventHandler OnLogError;

        public static void Initialise()
        {
            SaveLoad.EnsureSaveDirectory();
        }

        public static void Terminate()
        {
        }

        public static void Update()
        {
            PumpMessages();
        }

        private static void PumpMessages()
        {
            while (Messages.HasMessage())
            {
                Messages.PluginMessage msg;
                Messages.GetFirstMessage(out msg);
                try
                {
                    SaveLoad.ProcessMessage(msg);
                    switch (msg.type)
                    {
                        case Messages.MessageType.kSavedGame_Log:
                            if (OnLog != null) OnLog(msg);
                            break;
                        case Messages.MessageType.kSavedGame_LogWarning:
                            if (OnLogWarning != null) OnLogWarning(msg);
                            break;
                        case Messages.MessageType.kSavedGame_LogError:
                            if (OnLogError != null) OnLogError(msg);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
                Messages.RemoveFirstMessage();
            }
        }
    }

    public class Messages
    {
        public enum MessageType
        {
            kSavedGame_NotSet,
            kSavedGame_Log,
            kSavedGame_LogWarning,
            kSavedGame_LogError,
            kSavedGame_GameSaved,
            kSavedGame_GameLoaded,
            kSavedGame_GameDeleted,
            kSavedGame_Canceled,
            kSavedGame_SaveNoSpace,
            kSavedGame_SaveNotMounted,
            kSavedGame_SaveGenericError,
            kSavedGame_LoadCorrupted,
            kSavedGame_LoadNoData,
            kSavedGame_SaveCorrupted
        }

        public delegate void EventHandler(PluginMessage msg);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct PluginMessage
        {
            public MessageType type;
            public int dataSize;
            public IntPtr data;
        }

        private static readonly object SyncRoot = new object();
        private static readonly Queue<PluginMessage> Queue = new Queue<PluginMessage>();

        internal static void Enqueue(MessageType type, int dataSize = 0)
        {
            lock (SyncRoot)
            {
                PluginMessage msg = new PluginMessage
                {
                    type = type,
                    dataSize = dataSize,
                    data = IntPtr.Zero
                };
                Queue.Enqueue(msg);
            }
        }

        public static bool HasMessage()
        {
            lock (SyncRoot)
            {
                return Queue.Count > 0;
            }
        }

        public static void GetFirstMessage(out PluginMessage msg)
        {
            lock (SyncRoot)
            {
                msg = Queue.Count > 0 ? Queue.Peek() : default(PluginMessage);
            }
        }

        public static void RemoveFirstMessage()
        {
            lock (SyncRoot)
            {
                if (Queue.Count > 0)
                {
                    Queue.Dequeue();
                }
            }
        }
    }

    public class SaveLoad
    {
        public enum DialogSysmsgType
        {
            NOSPACE = 4,
            NOSPACE_CONTINUABLE = 8
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public class SavedGameSlotParams
        {
            public int userId;
            private int reserved;
            public string titleId;
            public string dirName;
            public string fileName;
            public string searchPath;
            public string newTitle;
            public string title;
            public string subTitle;
            public string detail;
            public string iconPath;
            public DialogSysmsgType noSpaceSysMsg;

            public SavedGameSlotParams()
            {
                userId = 0;
                reserved = 0;
                titleId = null;
                dirName = "";
                searchPath = "";
                fileName = "unitySaveData";
                noSpaceSysMsg = DialogSysmsgType.NOSPACE;
            }
        }

        private static readonly object IoLock = new object();
        private static byte[] _loadedGameData;

        public static bool IsDialogOpen => false;
        public static bool IsBusy => false;

        public static event Messages.EventHandler OnGameSaved;
        public static event Messages.EventHandler OnGameLoaded;
        public static event Messages.EventHandler OnGameDeleted;
        public static event Messages.EventHandler OnCanceled;
        public static event Messages.EventHandler OnSaveError;
        public static event Messages.EventHandler OnLoadError;
        public static event Messages.EventHandler OnLoadNoData;

        private static string ResolveDataRoot()
        {
            string dataRoot = Environment.GetEnvironmentVariable("KIDO_RECOMP_DATA");
            if (!string.IsNullOrEmpty(dataRoot)) return dataRoot;
            dataRoot = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_DATA");
            if (!string.IsNullOrEmpty(dataRoot)) return dataRoot;

            string[] candidates = new string[4];
            try { string dp = UnityEngine.Application.dataPath; if (!string.IsNullOrEmpty(dp)) candidates[0] = Path.GetDirectoryName(dp.TrimEnd('/', '\\')); } catch { }
            try
            {
                string loc = typeof(SaveLoad).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    string m = Path.GetDirectoryName(loc);
                    string d = !string.IsNullOrEmpty(m) ? Path.GetDirectoryName(m) : null;
                    candidates[1] = !string.IsNullOrEmpty(d) ? Path.GetDirectoryName(d) : null;
                }
            }
            catch { }
            try { candidates[2] = AppDomain.CurrentDomain.BaseDirectory; } catch { }
            try { candidates[3] = Environment.CurrentDirectory; } catch { }

            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (string.IsNullOrEmpty(c)) continue;
                string trimmed = c.TrimEnd('/', '\\');
                if (string.Equals(Path.GetFileName(trimmed), "build", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrEmpty(parent)) return parent;
                }
                return Path.Combine(trimmed, "recompdata");
            }
            return "recompdata";
        }

        internal static string GetSaveDirectory()
        {
            string dataRoot = ResolveDataRoot();
            return Path.Combine(dataRoot, "saves");
        }

        internal static void EnsureSaveDirectory()
        {
            try
            {
                string dir = GetSaveDirectory();
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[KidoRecomp.Save] Failed to create save directory: " + ex.Message);
            }
        }

        private static string ResolveSaveFilePath(SavedGameSlotParams slotParams)
        {
            EnsureSaveDirectory();
            string baseName = (slotParams != null && !string.IsNullOrEmpty(slotParams.fileName))
                ? slotParams.fileName
                : "KidoSaveData";
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                baseName = baseName.Replace(invalid, '_');
            }
            return Path.Combine(GetSaveDirectory(), baseName + ".sav");
        }

        public static uint Exists(SavedGameSlotParams slotParams)
        {
            // IMPORTANT: Always return 0u (OK/Exists) rather than 2157903880u (NOT_FOUND).
            // In KIDO's SonyPS4SavedGames.cs, m_ready is ONLY set inside OnGameLoaded.
            // Returning 0u ensures LoadGame() runs and fires kSavedGame_GameLoaded
            // (with GetLoadedGame() == null when no save exists yet), preventing
            // GameSystem.TrophyValidate() from deadlocking on first boot.
            return 0u;
        }

        public static bool LoadGame(SavedGameSlotParams slotParams, bool useDialogs)
        {
            lock (IoLock)
            {
                try
                {
                    string path = ResolveSaveFilePath(slotParams);
                    if (File.Exists(path))
                    {
                        byte[] bytes = File.ReadAllBytes(path);
                        _loadedGameData = bytes.Length > 0 ? bytes : null;
                        Messages.Enqueue(Messages.MessageType.kSavedGame_GameLoaded, bytes.Length);
                    }
                    else
                    {
                        _loadedGameData = null;
                        Messages.Enqueue(Messages.MessageType.kSavedGame_GameLoaded, 0);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[KidoRecomp.Save] LoadGame failed: " + ex.Message);
                    _loadedGameData = null;
                    Messages.Enqueue(Messages.MessageType.kSavedGame_GameLoaded, 0);
                    return false;
                }
            }
        }

        public static bool SaveGame(byte[] data, SavedGameSlotParams slotParams, bool useDialogs)
        {
            if (data == null)
            {
                Messages.Enqueue(Messages.MessageType.kSavedGame_SaveGenericError);
                return false;
            }

            lock (IoLock)
            {
                try
                {
                    string path = ResolveSaveFilePath(slotParams);
                    string tmpPath = path + ".tmp";
                    string bakPath = path + ".bak";

                    File.WriteAllBytes(tmpPath, data);
                    if (File.Exists(path))
                    {
                        if (File.Exists(bakPath)) File.Delete(bakPath);
                        File.Move(path, bakPath);
                    }
                    File.Move(tmpPath, path);

                    byte[] copy = new byte[data.Length];
                    Buffer.BlockCopy(data, 0, copy, 0, data.Length);
                    _loadedGameData = copy;

                    Messages.Enqueue(Messages.MessageType.kSavedGame_GameSaved, data.Length);
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[KidoRecomp.Save] SaveGame failed: " + ex.Message);
                    Messages.Enqueue(Messages.MessageType.kSavedGame_SaveGenericError);
                    return false;
                }
            }
        }

        public static bool Delete(SavedGameSlotParams slotParams, bool useDialogs)
        {
            lock (IoLock)
            {
                try
                {
                    string path = ResolveSaveFilePath(slotParams);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    _loadedGameData = null;
                    Messages.Enqueue(Messages.MessageType.kSavedGame_GameDeleted);
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[KidoRecomp.Save] Delete failed: " + ex.Message);
                    return false;
                }
            }
        }

        public static byte[] GetLoadedGame()
        {
            lock (IoLock)
            {
                return _loadedGameData;
            }
        }

        internal static void ProcessMessage(Messages.PluginMessage msg)
        {
            switch (msg.type)
            {
                case Messages.MessageType.kSavedGame_GameSaved:
                    if (OnGameSaved != null) OnGameSaved(msg);
                    break;
                case Messages.MessageType.kSavedGame_GameLoaded:
                    if (OnGameLoaded != null) OnGameLoaded(msg);
                    break;
                case Messages.MessageType.kSavedGame_GameDeleted:
                    if (OnGameDeleted != null) OnGameDeleted(msg);
                    break;
                case Messages.MessageType.kSavedGame_Canceled:
                    if (OnCanceled != null) OnCanceled(msg);
                    break;
                case Messages.MessageType.kSavedGame_SaveNoSpace:
                case Messages.MessageType.kSavedGame_SaveNotMounted:
                case Messages.MessageType.kSavedGame_SaveGenericError:
                case Messages.MessageType.kSavedGame_SaveCorrupted:
                    if (OnSaveError != null) OnSaveError(msg);
                    break;
                case Messages.MessageType.kSavedGame_LoadCorrupted:
                    if (OnLoadError != null) OnLoadError(msg);
                    break;
                case Messages.MessageType.kSavedGame_LoadNoData:
                    if (OnLoadNoData != null) OnLoadNoData(msg);
                    break;
            }
        }
    }
}
