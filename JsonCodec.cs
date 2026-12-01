using System.Collections.Generic;
#if NET10_0_OR_GREATER
using System.Text.Json;
#else
using System.Web.Script.Serialization;
#endif

namespace LumaCut
{
    // Both applications read the same last-edit.json and speak the same JSON IPC protocol.
    internal sealed class JsonCodec
    {
#if NET10_0_OR_GREATER
        // EditRecord and Clip are field-based to preserve the original file format.
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };

        public string Write<T>(T value) { return JsonSerializer.Serialize(value, Options); }
        public T Read<T>(string text) { return JsonSerializer.Deserialize<T>(text, Options); }

        public Dictionary<string, object> PlayerEvent(string text)
        {
            using (var doc = JsonDocument.Parse(text))
            {
                var values = new Dictionary<string, object>();
                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    var item = property.Value;
                    switch (item.ValueKind)
                    {
                        case JsonValueKind.String: values.Add(property.Name, item.GetString()); break;
                        case JsonValueKind.Number: values.Add(property.Name, item.GetDouble()); break;
                        case JsonValueKind.True:
                        case JsonValueKind.False: values.Add(property.Name, item.GetBoolean()); break;
                        // Only scalar fields of observed time, pause, EOF and load events enter the player.
                    }
                }
                return values;
            }
        }
#else
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        public string Write<T>(T value) { return serializer.Serialize(value); }
        public T Read<T>(string text) { return serializer.Deserialize<T>(text); }
        public Dictionary<string, object> PlayerEvent(string text) { return Read<Dictionary<string, object>>(text); }
#endif
    }
}
