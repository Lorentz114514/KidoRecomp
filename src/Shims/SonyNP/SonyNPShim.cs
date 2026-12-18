using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Sony.NP
{
    public enum ServiceTypes
    {
        Invalid,
        ActivityFeed,
        Auth,
        Challenge,
        Commerce,
        Core,
        EventsClient,
        Friends,
        Matching,
        Messaging,
        NetworkUtils,
        Notification,
        NpUtils,
        Presence,
        Ranking,
        Session,
        SharedMedia,
        SocialMedia,
        Tournament,
        Trophy,
        Tss,
        Tus,
        UserProfile,
        WordFilter,
        Size
    }

    public enum FunctionTypes
    {
        Invalid,
        ActivityFeedGetSharedVideos,
        ActivityFeedGetPlayedWith,
        ActivityFeedPostPlayedWith,
        ActivityFeedGetWhoLiked,
        ActivityFeedSetLiked,
        ActivityFeedGetFeed,
        ActivityFeedPostInGameStory,
        AuthGetAuthCode,
        AuthGetIdToken,
        ChallengeConsumeChallenge,
        ChallengeSendChallenge,
        ChallengeGetReceivedChallenges,
        ChallengeGetChallengeData,
        ChallengeGetChallengeThumbnail,
        CommerceGetCategories,
        CommerceGetProducts,
        CommerceGetServiceEntitlements,
        CommerceConsumeServiceEntitlement,
        CommerceDisplayCategoryBrowseDialog,
        CommerceDisplayProductBrowseDialog,
        CommerceDisplayVoucherCodeInputDialog,
        CommerceDisplayCheckoutDialog,
        CommerceDisplayJoinPlusDialog,
        CommerceDisplayDownloadListDialog,
        CommerceSetPsStoreIconDisplayState,
        CommerceGetContainers,
        CoreTerminateService,
        EventsClientGetEvent,
        FriendsGetFriends,
        FriendsGetFriendsOfFriends,
        FriendsGetBlockedUsers,
        FriendsDisplayFriendRequestDialog,
        FriendsDisplayBlockUserDialog,
        MatchingSetInitConfiguration,
        MatchingGetWorlds,
        MatchingCreateRoom,
        MatchingLeaveRoom,
        MatchingSearchRooms,
        MatchingJoinRoom,
        MatchingGetRoomPingTime,
        MatchingKickOutRoomMember,
        MatchingSendRoomMessage,
        MatchingGetAttributes,
        MatchingSetRoomInfo,
        MatchingSendInvitation,
        MatchingGetData,
        MatchingSetMembersAsRecentlyMet,
        MessagingSendInGameMessage,
        MessagingSendGameDataMessage,
        MessagingDisplayReceivedGameDataMessagesDialog,
        MessagingGetReceivedGameDataMessages,
        MessagingConsumeGameDataMessage,
        MessagingGetGameDataMessageThumbnail,
        MessagingGetGameDataMessageAttachment,
        NetworkUtilsGetBandwidthInfo,
        NetworkUtilsGetBasicNetworkInfo,
        NetworkUtilsGetDetailedNetworkInfo,
        NotificationRefreshRoom,
        NotificationNewRoomMessage,
        NotificationDialogOpened,
        NotificationDialogClosed,
        NotificationUserStateChange,
        NotificationNetStateChange,
        NotificationNewInGameMessage,
        NotificationUpdateFriendsList,
        NotificationNewInvitation,
        NotificationNewGameDataMessage,
        NotificationUpdateFriendPresence,
        NotificationUpdateBlockedUsersList,
        NotificationAborted,
        NpUtilsDisplaySigninDialog,
        NpUtilsSetTitleIdForDevelopment,
        NpUtilsCheckAvailability,
        NpUtilsCheckPsPlusAccess,
        NpUtilsGetAccountIdByOnlineId,
        NpUtilsGetOnlineIdByAccountId,
        PresenceSetPresence,
        PresenceGetPresence,
        PresenceDeletePresence,
        RankingSetScore,
        RankingGetRangeOfRanks,
        RankingGetFriendsRanks,
        RankingGetUsersRanks,
        RankingSetGameData,
        RankingGetGameData,
        SessionSendInvitation,
        SessionDisplayReceivedInvitationsDialog,
        SessionGetReceivedInvitations,
        SessionGetInvitationData,
        SessionConsumeInvitation,
        SessionGetData,
        SessionLeave,
        SessionUpdate,
        SessionGetInfo,
        SessionJoin,
        SessionSearch,
        SessionCreate,
        SharedMediaGetScreenshots,
        SharedMediaGetBroadcasts,
        SharedMediaGetVideos,
        SocialMediaPostMessageToFacebook,
        TournamentSearchEvents,
        TournamentGetEvent,
        TournamentGetRegisteredUsers,
        TournamentGetRegisteredTeams,
        TournamentGetRegisteredRoster,
        TournamentGetBracket,
        TournamentSendUserMatchReport,
        TournamentSendTeamMatchReport,
        TrophyRegisterTrophyPack,
        TrophyUnlock,
        TrophySetScreenshot,
        TrophyGetUnlockedTrophies,
        TrophyDisplayTrophyListDialog,
        TrophyGetTrophyPackSummary,
        TrophyGetTrophyPackGroup,
        TrophyGetTrophyPackTrophy,
        TssGetData,
        TusGetVariables,
        TusSetVariables,
        TusGetFriendsVariable,
        TusAddToAndGetVariable,
        TusTryAndSetVariable,
        TusGetData,
        TusSetData,
        TusDeleteData,
        TusGetUsersVariable,
        TusGetUsersDataStatus,
        TusGetFriendsDataStatus,
        UserProfileGetNpProfiles,
        UserProfileGetVerifiedAccountsForTitle,
        UserProfileDisplayUserProfileDialog,
        UserProfileDisplayGriefReportingDialog,
        WordfilterFilterComment,
        NumFunctionTypes,
        NotificationSessionInvitationEvent,
        NotificationPlayTogetherHostEvent,
        NotificationGameCustomDataEvent,
        NpUtilsCheckPlus,
        NpUtilsGetParentalControlInfo
    }

    public enum PushNotificationsFlags
    {
        None = 0,
        NewGameDataMessage = 1,
        NewInvitation = 2,
        UpdateBlockedUsersList = 4,
        UpdateFriendPresence = 8,
        UpdateFriendsList = 0x10,
        NewInGameMessage = 0x20
    }

    public enum Affinity
    {
        Core2 = 4,
        Core3 = 8,
        Core4 = 16,
        Core5 = 32,
        AllCores = 60
    }

    public struct ThreadSettings
    {
        public Affinity affinity;
        public void Init() { affinity = Affinity.AllCores; }
    }

    public struct ContentRestriction
    {
        private int defaultAgeRestriction;
        public int DefaultAgeRestriction { set { defaultAgeRestriction = value; } }
        public void Init() { defaultAgeRestriction = 0; }
    }

    [Obsolete("ServerPushNotifications is deprecated, please use PushNotificationsFlags instead.")]
    public struct ServerPushNotifications
    {
        public void Init() { }
    }

    public struct MemoryPools
    {
        public ulong JsonPoolSize { get; set; }
        public ulong SslPoolSize { get; set; }
        public ulong MatchingPoolSize { get; set; }
        public ulong MatchingSslPoolSize { get; set; }

        public void Init()
        {
            JsonPoolSize = 4194304uL;
            SslPoolSize = 262144uL;
            MatchingPoolSize = 524288uL;
            MatchingSslPoolSize = 196608uL;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public class InitToolkit
    {
        public ContentRestriction contentRestrictions;
        #pragma warning disable 0618
        public ServerPushNotifications serverPushNotifications;
        #pragma warning restore 0618
        private PushNotificationsFlags serverPushNotificationsFlags;
        private bool notificationsFlagsSet;
        public ThreadSettings threadSettings;
        public MemoryPools memoryPools;

        public InitToolkit()
        {
            contentRestrictions.Init();
            serverPushNotifications.Init();
            threadSettings.Init();
            memoryPools.Init();
            serverPushNotificationsFlags = PushNotificationsFlags.None;
            notificationsFlagsSet = false;
        }

        public void SetPushNotificationsFlags(PushNotificationsFlags pushNotifications)
        {
            serverPushNotificationsFlags = pushNotifications;
            notificationsFlagsSet = true;
        }

        public void CheckValid() { }
    }

    public struct InitResult
    {
        internal bool initialized;
        internal uint sceSDKVersion;
        internal Version dllVersion;
        public bool Initialized => initialized;
    }

    public class ServerErrorManaged
    {
        public string JsonData => string.Empty;
        public long WebApiNextAvailableTime => 0L;
        public int HttpStatusCode => 0;
    }

    public class NpToolkitException : Exception
    {
        public string ExtendedMessage => Message;
        public NpToolkitException(string message) : base(message) { }
    }

    public class Core
    {
        public enum OptionalBoolean { notSet, setTrue, setFalse }
        public enum PlatformType { none, ps3, psVita, ps4 }

        public enum ReturnCodes : uint
        {
            SUCCESS = 0u,
            DIALOG_RESULT_OK = 0u,
            DIALOG_RESULT_USER_CANCELED = 1u,
            TROPHY_PLATINUM_UNLOCKED = 1u
        }

        public struct UserServiceUserId
        {
            public const int UserIdInvalid = -1;
            internal int id;
            public override string ToString() => "0x" + id.ToString("X8");
            public static implicit operator UserServiceUserId(int value) => new UserServiceUserId { id = value };
        }

        public class EmptyResponse : ResponseBase { }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public class RequestBase
    {
        internal ServiceTypes serviceType;
        internal FunctionTypes functionType;
        internal Core.UserServiceUserId userId;
        internal bool async = true;

        public FunctionTypes FunctionType => functionType;
        public Core.UserServiceUserId UserId { set { userId = value; } }

        internal RequestBase(ServiceTypes serviceType, FunctionTypes functionType)
        {
            userId.id = 1;
            this.serviceType = serviceType;
            this.functionType = functionType;
        }
    }

    public class ResponseBase
    {
        internal int returnCode;
        internal bool locked;
        internal ServerErrorManaged serverError;

        public int ReturnCodeValue => returnCode;
        public Core.ReturnCodes ReturnCode => (Core.ReturnCodes)returnCode;
        public bool Locked => locked;
        public ServerErrorManaged ServerError => serverError;
        public bool HasServerError => serverError != null;

        public string ConvertReturnCodeToString(FunctionTypes apiCalled)
        {
            return "(0x" + returnCode.ToString("X8") + ") (SUCCESS)";
        }
    }

    public class NpCallbackEvent
    {
        internal ServiceTypes service;
        internal FunctionTypes apiCalled;
        internal uint npRequestId;
        internal ResponseBase response;
        internal Core.UserServiceUserId userId;
        internal RequestBase request;

        public ServiceTypes Service => service;
        public FunctionTypes ApiCalled => apiCalled;
        public uint NpRequestId => npRequestId;
        public ResponseBase Response => response;
        public Core.UserServiceUserId UserId => userId;
    }

    public class Main
    {
        public delegate void EventHandler(NpCallbackEvent npEvent);
        public static event EventHandler OnAsyncEvent;

        public static InitResult Initialize(InitToolkit initParams)
        {
            Trophies.LoadPersistedTrophies();
            return new InitResult
            {
                initialized = true,
                sceSDKVersion = 0x05008000u,
                dllVersion = new Version(5, 0, 6878, 19331)
            };
        }

        internal static void DispatchAsync(ServiceTypes service, FunctionTypes api, uint reqId, RequestBase req, ResponseBase resp)
        {
            EventHandler handler = OnAsyncEvent;
            if (handler == null) return;

            NpCallbackEvent ev = new NpCallbackEvent
            {
                service = service,
                apiCalled = api,
                npRequestId = reqId,
                request = req,
                response = resp,
                userId = req != null ? req.userId : 1
            };

            try
            {
                handler(ev);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    public class Trophies
    {
        [StructLayout(LayoutKind.Sequential)]
        public class RegisterTrophyPackRequest : RequestBase
        {
            public RegisterTrophyPackRequest() : base(ServiceTypes.Trophy, FunctionTypes.TrophyRegisterTrophyPack) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        public class UnlockTrophyRequest : RequestBase
        {
            internal int trophyId = -1;
            public int TrophyId { set { trophyId = value; } }
            public UnlockTrophyRequest() : base(ServiceTypes.Trophy, FunctionTypes.TrophyUnlock) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        public class GetUnlockedTrophiesRequest : RequestBase
        {
            public GetUnlockedTrophiesRequest() : base(ServiceTypes.Trophy, FunctionTypes.TrophyGetUnlockedTrophies) { }
        }

        public class UnlockedTrophiesResponse : ResponseBase
        {
            internal int[] trophyIds = new int[0];
            public int[] TrophyIds => trophyIds;
        }

        private static readonly object TrophyLock = new object();
        private static readonly HashSet<int> UnlockedSet = new HashSet<int>();
        private static int _nextRequestId = 1;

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
                string loc = typeof(Trophies).Assembly.Location;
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

        private static string GetTrophiesFilePath()
        {
            string dataRoot = ResolveDataRoot();
            string savesDir = Path.Combine(dataRoot, "saves");
            if (!Directory.Exists(savesDir))
            {
                Directory.CreateDirectory(savesDir);
            }
            return Path.Combine(savesDir, "trophies.json");
        }

        internal static void LoadPersistedTrophies()
        {
            lock (TrophyLock)
            {
                UnlockedSet.Clear();
                try
                {
                    string path = GetTrophiesFilePath();
                    if (!File.Exists(path)) return;

                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    int openIdx = raw.IndexOf('[');
                    int closeIdx = raw.IndexOf(']');
                    if (openIdx >= 0 && closeIdx > openIdx)
                    {
                        string inner = raw.Substring(openIdx + 1, closeIdx - openIdx - 1);
                        string[] parts = inner.Split(',');
                        for (int i = 0; i < parts.Length; i++)
                        {
                            string s = parts[i].Trim();
                            int id;
                            if (s.Length > 0 && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                            {
                                if (id >= 0 && id < 64) UnlockedSet.Add(id);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[KidoRecomp.Trophies] Failed to read trophies.json: " + ex.Message);
                }
            }
        }

        private static void SavePersistedTrophies()
        {
            try
            {
                string path = GetTrophiesFilePath();
                List<int> sorted = new List<int>(UnlockedSet);
                sorted.Sort();

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("{");
                sb.Append("  \"unlocked\": [");
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(sorted[i].ToString(CultureInfo.InvariantCulture));
                }
                sb.AppendLine("]");
                sb.AppendLine("}");

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[KidoRecomp.Trophies] Failed to save trophies.json: " + ex.Message);
            }
        }

        public static int RegisterTrophyPack(RegisterTrophyPackRequest request, Core.EmptyResponse response)
        {
            int reqId = _nextRequestId++;
            if (response != null)
            {
                response.returnCode = 0;
                response.locked = false;
            }
            Main.DispatchAsync(ServiceTypes.Trophy, FunctionTypes.TrophyRegisterTrophyPack, (uint)reqId, request, response);
            return reqId;
        }

        public static int GetUnlockedTrophies(GetUnlockedTrophiesRequest request, UnlockedTrophiesResponse response)
        {
            int reqId = _nextRequestId++;
            if (response != null)
            {
                lock (TrophyLock)
                {
                    int[] arr = new int[UnlockedSet.Count];
                    UnlockedSet.CopyTo(arr);
                    Array.Sort(arr);
                    response.trophyIds = arr;
                    response.returnCode = 0;
                    response.locked = false;
                }
            }
            Main.DispatchAsync(ServiceTypes.Trophy, FunctionTypes.TrophyGetUnlockedTrophies, (uint)reqId, request, response);
            return reqId;
        }

        public static int UnlockTrophy(UnlockTrophyRequest request, Core.EmptyResponse response)
        {
            int reqId = _nextRequestId++;
            if (request != null && request.trophyId >= 0)
            {
                lock (TrophyLock)
                {
                    if (UnlockedSet.Add(request.trophyId))
                    {
                        Debug.Log("[KidoRecomp.Trophies] Trophy unlocked: #" + request.trophyId);
                        SavePersistedTrophies();
                    }
                }
            }
            if (response != null)
            {
                response.returnCode = 0;
                response.locked = false;
            }
            Main.DispatchAsync(ServiceTypes.Trophy, FunctionTypes.TrophyUnlock, (uint)reqId, request, response);
            return reqId;
        }
    }
}
