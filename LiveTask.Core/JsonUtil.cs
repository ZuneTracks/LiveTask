using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core
{
    /// <summary>
    /// JSON helpers. Date parsing is disabled so Graph dateTime strings survive round trips untouched.
    /// </summary>
    public static class JsonUtil
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None,
            DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind,
            NullValueHandling = NullValueHandling.Include,
            Formatting = Formatting.None
        };

        public static JObject ParseObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            using (var stringReader = new StringReader(json))
            using (var reader = new JsonTextReader(stringReader) { DateParseHandling = DateParseHandling.None })
            {
                return JObject.Load(reader);
            }
        }

        public static string Serialize(object value)
        {
            return JsonConvert.SerializeObject(value, Settings);
        }

        public static T Deserialize<T>(string json)
        {
            return JsonConvert.DeserializeObject<T>(json, Settings);
        }

        public static string GetString(JObject obj, string name)
        {
            JToken token;
            if (obj == null || !obj.TryGetValue(name, out token) || token.Type == JTokenType.Null)
            {
                return null;
            }

            return (string)token;
        }
    }
}
