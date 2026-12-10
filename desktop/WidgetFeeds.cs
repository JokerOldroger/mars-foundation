using System.Globalization;
using System.Text.Json.Nodes;

namespace DialConsole;

internal static class WidgetFeeds
{
    static async Task<JsonObject> Read(HttpClient client,Uri url){
        if(url.Scheme!="https")throw new ArgumentException("HTTPS required");
        return JsonNode.Parse(await client.GetStringAsync(url))!.AsObject();
    }
    public static async Task<string> Query(HttpClient client,string widget,string selection,string template){
        string encoded=Uri.EscapeDataString(selection.Trim());
        var culture=CultureInfo.InvariantCulture;
        if(template!=""){
            var q=await Read(client,new Uri(template.Replace("{value}",encoded)));
            var age=DateTimeOffset.UtcNow-DateTimeOffset.Parse(q.S("asOf"),culture);
            return age>TimeSpan.FromMinutes(30)?"Stale":q.S("display");
        }
        if(encoded=="")return widget=="Weather"?"Set location":"Set symbol";
        if(widget=="Weather"){
            var places=await Read(client,new Uri($"https://geocoding-api.open-meteo.com/v1/search?name={encoded}&count=1"));
            var place=places["results"]?.AsArray().FirstOrDefault();
            if(place==null)return "Place not found";
            var lat=place["latitude"]!.GetValue<double>().ToString(culture);
            var lon=place["longitude"]!.GetValue<double>().ToString(culture);
            var data=await Read(client,new Uri($"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,weather_code&timeformat=unixtime"));
            var current=data["current"]!.AsObject();
            if(DateTimeOffset.UtcNow-DateTimeOffset.FromUnixTimeSeconds(current["time"]!.GetValue<long>())>TimeSpan.FromHours(1))return "Stale";
            int w=current.I("weather_code");string condition=w switch{0=>"Clear",<=3=>"Cloud",45 or 48=>"Fog",>=95=>"Storm",>=71 and <=77 or 85 or 86=>"Snow",_=>"Rain"};
            return Math.Round(current["temperature_2m"]!.GetValue<double>()).ToString(culture)+"C "+condition;
        }
        string? key=Environment.GetEnvironmentVariable("DIAL_ALPHA_VANTAGE_KEY");
        if(string.IsNullOrWhiteSpace(key))return "Set API key";
        var quote=await Read(client,new Uri($"https://www.alphavantage.co/query?function=GLOBAL_QUOTE&symbol={encoded}&apikey={Uri.EscapeDataString(key)}"));
        var item=quote["Global Quote"]?.AsObject();
        if(item==null||!decimal.TryParse(item.S("05. price"),NumberStyles.Number,culture,out var price))return "No quote";
        var day=DateOnly.ParseExact(item.S("07. latest trading day"),"yyyy-MM-dd",culture);
        return (DateOnly.FromDateTime(DateTime.UtcNow).DayNumber-day.DayNumber>1?"Stale ":"")+price.ToString("0.##",culture);
    }
}

