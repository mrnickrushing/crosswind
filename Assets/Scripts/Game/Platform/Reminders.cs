using System;
using Crosswind.Core;
using UnityEngine;
#if UNITY_IOS
using Unity.Notifications.iOS;
#elif UNITY_ANDROID
using Unity.Notifications.Android;
#endif

namespace Crosswind.Game
{
    /// <summary>
    /// Local reminder notifications (<see cref="Sim.ReminderPlan"/>), scheduled when the game goes to the background
    /// and cleared when it comes back. iOS is asked for permission after the first build that takes time ("we'll
    /// tell you when it's done"), never at launch. Settings can turn them off. Android: one channel ("Airport
    /// reminders"), and Android 13 and later ask for permission at the same moment iOS does.
    /// </summary>
    public static class Reminders
    {
        const string AskedKey = "notif.asked", OffKey = "notif.off";

        public static bool On
        {
            get { return PlayerPrefs.GetInt(OffKey, 0) == 0; }
            set { PlayerPrefs.SetInt(OffKey, value ? 0 : 1); PlayerPrefs.Save(); if (!value) Clear(); else AskOnce(); }
        }

        public static void AskOnce()
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (PlayerPrefs.GetInt(AskedKey, 0) == 1) return;
            PlayerPrefs.SetInt(AskedKey, 1);
            PlayerPrefs.Save();
            GameRoot.Instance.StartCoroutine(Ask());
#elif UNITY_ANDROID && !UNITY_EDITOR
            Channel();
            if (PlayerPrefs.GetInt(AskedKey, 0) == 1) return;
            PlayerPrefs.SetInt(AskedKey, 1);
            PlayerPrefs.Save();
            GameRoot.Instance.StartCoroutine(AskAndroid());
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        const string ChannelId = "crosswind.reminders";
        static bool _channel;
        static void Channel()
        {
            if (_channel) return;
            _channel = true;
            AndroidNotificationCenter.RegisterNotificationChannel(new AndroidNotificationChannel
            {
                Id = ChannelId, Name = "Airport reminders", Importance = Importance.Default,
                Description = "Builders and research finished, a free crate, an airport that has earned all it can.",
            });
        }

        static System.Collections.IEnumerator AskAndroid()
        {
            var req = new PermissionRequest();
            while (req.Status == PermissionStatus.RequestPending) yield return null;
            Telemetry.Track("Reminders.permission", ("Reminders.granted", req.Status == PermissionStatus.Allowed ? "true" : "false"));
        }

        static System.Collections.IEnumerator OpenedBy(Action<string> mark)
        {
            AndroidNotificationIntentData intent = null;
            try { intent = AndroidNotificationCenter.GetLastNotificationIntent(); } catch (Exception) { }
            mark(intent != null ? intent.Notification.IntentData : null);
            yield break;
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        static System.Collections.IEnumerator Ask()
        {
            using (var req = new AuthorizationRequest(AuthorizationOption.Alert | AuthorizationOption.Badge | AuthorizationOption.Sound, false))
            {
                while (!req.IsFinished) yield return null;
                Telemetry.Track("Reminders.permission", ("Reminders.granted", req.Granted ? "true" : "false"));
            }
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        static System.Collections.IEnumerator OpenedBy(Action<string> mark)
        {
            var op = iOSNotificationCenter.QueryLastRespondedNotification();
            yield return op;
            mark(op.State == QueryLastRespondedNotificationState.HaveRespondedNotification && op.Notification != null ? op.Notification.Data : null);
        }
#endif

        static string _lastOpener;

        /// <summary>Launch and resume: counts the sitting if a reminder was tapped to start it. Each scheduled set carries
        /// its own stamp, and a stamp is counted once (the phone keeps answering with the last one tapped).</summary>
        public static void NotedOpen()
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (GameRoot.Instance == null) return;
            GameRoot.Instance.StartCoroutine(OpenedBy(stamp =>
            {
                if (string.IsNullOrEmpty(stamp) || stamp == _lastOpener) return;
                _lastOpener = stamp;
                Telemetry.Track("Reminders.opened");
            }));
#endif
        }

        /// <summary>Clears pending and delivered reminders and the badge (launch and resume).</summary>
        public static void Clear()
        {
#if UNITY_IOS && !UNITY_EDITOR
            iOSNotificationCenter.RemoveAllScheduledNotifications();
            iOSNotificationCenter.RemoveAllDeliveredNotifications();
            iOSNotificationCenter.ApplicationBadge = 0;
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidNotificationCenter.CancelAllNotifications();
#endif
        }

        /// <summary>Schedules the plan (going to the background).</summary>
        public static void Schedule()
        {
#if UNITY_IOS && !UNITY_EDITOR
            Clear();
            if (GameRoot.Home == null || !On) return;
            if (iOSNotificationCenter.GetNotificationSettings().AuthorizationStatus != AuthorizationStatus.Authorized) return;
            int i = 0;
            string stamp = "cw" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var r in GameRoot.Home.ReminderPlan())
            {
                iOSNotificationCenter.ScheduleNotification(new iOSNotification
                {
                    Data = stamp,
                    Identifier = "crosswind." + (i++),
                    Title = r.Title,
                    Body = r.Body,
                    ShowInForeground = false,
                    ForegroundPresentationOption = PresentationOption.Alert | PresentationOption.Sound,
                    Trigger = new iOSNotificationTimeIntervalTrigger { TimeInterval = TimeSpan.FromSeconds(Math.Max(1, r.In)), Repeats = false },
                });
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            Clear();
            if (GameRoot.Home == null || !On) return;
            if (AndroidNotificationCenter.UserPermissionToPost != PermissionStatus.Allowed) return;
            Channel();
            string stamp = "cw" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var r in GameRoot.Home.ReminderPlan())
                AndroidNotificationCenter.SendNotification(new AndroidNotification
                {
                    IntentData = stamp,
                    Title = r.Title, Text = r.Body, SmallIcon = "icon_0",
                    FireTime = DateTime.Now.AddSeconds(Math.Max(1, r.In)),
                }, ChannelId);
#endif
        }
    }
}
