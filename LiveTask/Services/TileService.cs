using System;
using System.Collections.Generic;
using LiveTask.Core.Models;
using LiveTask.Core.Tiles;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace LiveTask.Services
{
    internal static class TileService
    {
        public static void Update(IReadOnlyList<TodoTask> tasks)
        {
            try
            {
                var today = DateTime.Today;
                var tiles = TileUpdateManager.CreateTileUpdaterForApplication();
                var xml = TileContentBuilder.Build(tasks, today);
                if (xml == null)
                {
                    tiles.Clear();
                }
                else
                {
                    tiles.Update(new TileNotification(Load(xml)));
                }

                var badges = BadgeUpdateManager.CreateBadgeUpdaterForApplication();
                var count = TileContentBuilder.GetBadgeCount(tasks, today);
                if (count == 0)
                {
                    badges.Clear();
                }
                else
                {
                    badges.Update(new BadgeNotification(Load("<badge value=\"" + count + "\"/>")));
                }
            }
            catch (Exception)
            {
                // Tile updates are best effort (e.g. the notification platform may be unavailable).
            }
        }

        public static void Clear()
        {
            try
            {
                TileUpdateManager.CreateTileUpdaterForApplication().Clear();
                BadgeUpdateManager.CreateBadgeUpdaterForApplication().Clear();
            }
            catch (Exception)
            {
            }
        }

        private static XmlDocument Load(string xml)
        {
            var doc = new XmlDocument();
            doc.LoadXml(xml);
            return doc;
        }
    }
}
