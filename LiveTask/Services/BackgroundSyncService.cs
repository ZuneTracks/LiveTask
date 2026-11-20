using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel.Background;

namespace LiveTask.Services
{
    /// <summary>
    /// In-process background tasks (handled by App.OnBackgroundActivated) that sync periodically
    /// and whenever an internet connection becomes available.
    /// </summary>
    internal static class BackgroundSyncService
    {
        private const string TimerTaskName = "LiveTask.TimerSync";
        private const string NetworkTaskName = "LiveTask.NetworkSync";

        public static async Task RegisterAsync()
        {
            try
            {
                var access = await BackgroundExecutionManager.RequestAccessAsync();
                if (access != BackgroundAccessStatus.AlwaysAllowed && access != BackgroundAccessStatus.AllowedSubjectToSystemPolicy)
                {
                    return;
                }

                Register(TimerTaskName, new TimeTrigger(15, false));
                Register(NetworkTaskName, new SystemTrigger(SystemTriggerType.InternetAvailable, false));
            }
            catch (Exception)
            {
                // Background sync is optional; the app still syncs while it's open.
            }
        }

        public static void Unregister()
        {
            foreach (var registration in BackgroundTaskRegistration.AllTasks.Values.ToList())
            {
                if (registration.Name == TimerTaskName || registration.Name == NetworkTaskName)
                {
                    registration.Unregister(true);
                }
            }
        }

        public static async Task RunAsync(IBackgroundTaskInstance instance)
        {
            var deferral = instance.GetDeferral();
            try
            {
                await AppServices.EnsureInitializedAsync();
                if (AppServices.Auth.IsSignedIn)
                {
                    await AppServices.Sync.SyncAsync();
                    AppServices.UpdateTileAndReminders();
                }
            }
            catch (Exception)
            {
                // Never let a background failure crash the process.
            }
            finally
            {
                deferral.Complete();
            }
        }

        private static void Register(string name, IBackgroundTrigger trigger)
        {
            if (BackgroundTaskRegistration.AllTasks.Values.Any(t => t.Name == name))
            {
                return;
            }

            var builder = new BackgroundTaskBuilder { Name = name };
            builder.SetTrigger(trigger);
            builder.AddCondition(new SystemCondition(SystemConditionType.InternetAvailable));
            builder.Register();
        }
    }
}
