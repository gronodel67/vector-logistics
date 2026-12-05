using System.Collections.Generic;
using Newtonsoft.Json;
namespace VectorLogistics.Infrastructure
{
    public static class SystemJson
    {
        public static Dictionary<string,string> ParseStrings(string json) {return JsonConvert.DeserializeObject<Dictionary<string,string>>(json);}
        public static string Write(object value) {return JsonConvert.SerializeObject(value,Formatting.Indented);}
    }
}
