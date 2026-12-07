using System.Globalization;
using System.Net;
using System.Text.Json;
using WebScraper.Interfaces;
using WebScraper.Models;

namespace WebScraper.Scrapers;

public class AmBiletScraper : IScraper
{
    private const string BaseUrl = "https://www.ambilet.ro/api/proxy.php";
    private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

    public AmBiletScraper()
    {
        http.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        http.DefaultRequestHeaders.Add("Accept", "application/json");
    }

    public async Task<List<EventModel>> ScrapeEvents(DateTime startDate, int daysToScrape)
    {
        Console.WriteLine("Now from AmBilet");
        var scrapedEvents = new List<EventModel>();
        if (daysToScrape <= 0) return scrapedEvents;

        var seen = new HashSet<string>();
        DateTime rangeStart = startDate.Date;
        DateTime rangeEnd = rangeStart.AddDays(daysToScrape);

        int lastPage = 1;

        for (int page = 1; page <= lastPage; page++)
        {
            string jsonText;
            try
            {
                jsonText = await http.GetStringAsync($"{BaseUrl}?action=events&page={page}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"AmBilet page {page}: {ex.Message}");
                break;
            }

            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;

            if (root.TryGetProperty("meta", out var metaProp) &&
                metaProp.TryGetProperty("last_page", out var lastPageProp) &&
                lastPageProp.TryGetInt32(out int parsedLastPage))
            {
                lastPage = parsedLastPage;
            }

            if (!root.TryGetProperty("data", out var dataProp) || dataProp.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            int added = 0;

            foreach (var item in dataProp.EnumerateArray())
            {
                if (item.TryGetProperty("is_cancelled", out var cancelProp) && cancelProp.ValueKind == JsonValueKind.True)
                {
                    continue;
                }

                string? city = null;
                if (item.TryGetProperty("venue_city", out var cityProp) && cityProp.ValueKind == JsonValueKind.String)
                {
                    city = cityProp.GetString();
                }
                if (string.IsNullOrEmpty(city))
                {
                    continue;
                }

                string? title = null;
                if (item.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
                {
                    title = nameProp.GetString();
                }
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                DateTime? start = null;
                DateTime? end = null;
                string? time = null;

                if (item.TryGetProperty("starts_at", out var startsProp) && startsProp.ValueKind == JsonValueKind.String)
                {
                    string? startsAt = startsProp.GetString();
                    if (!string.IsNullOrEmpty(startsAt) &&
                        DateTime.TryParse(startsAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var startsDt))
                    {
                        start = startsDt.Date;
                        if (startsDt.TimeOfDay != TimeSpan.Zero)
                        {
                            time = startsDt.ToString("HH:mm");
                        }
                    }
                }

                if (item.TryGetProperty("range_start_date", out var rStartProp) && rStartProp.ValueKind == JsonValueKind.String)
                {
                    string? rStartStr = rStartProp.GetString();
                    if (!string.IsNullOrEmpty(rStartStr) &&
                        DateTime.TryParse(rStartStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var rStart))
                    {
                        start = rStart.Date;
                    }
                }

                if (item.TryGetProperty("range_end_date", out var rEndProp) && rEndProp.ValueKind == JsonValueKind.String)
                {
                    string? rEndStr = rEndProp.GetString();
                    if (!string.IsNullOrEmpty(rEndStr) &&
                        DateTime.TryParse(rEndStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var rEnd))
                    {
                        end = rEnd.Date;
                    }
                }

                if (start == null) continue;
                if (end == null || end < start.Value) end = start.Value;

                if (end.Value < rangeStart || start.Value >= rangeEnd)
                {
                    continue;
                }

                string? slug = null;
                if (item.TryGetProperty("slug", out var slugProp) && slugProp.ValueKind == JsonValueKind.String)
                {
                    slug = slugProp.GetString();
                }

                string key;
                if (!string.IsNullOrEmpty(slug))
                {
                    key = slug;
                }
                else
                {
                    key = title.Trim() + start.Value.ToString("yyyy-MM-dd");
                }

                if (!seen.Add(key)) continue;

                string? description = null;
                if (item.TryGetProperty("short_description", out var descProp) && descProp.ValueKind == JsonValueKind.String)
                {
                    string? rawDesc = descProp.GetString();
                    if (!string.IsNullOrWhiteSpace(rawDesc))
                    {
                        string decoded = WebUtility.HtmlDecode(rawDesc);
                        string[] words = decoded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        if (words.Length > 0)
                        {
                            description = string.Join(" ", words);
                        }
                    }
                }

                string? location = null;
                if (item.TryGetProperty("venue_name", out var venueProp) && venueProp.ValueKind == JsonValueKind.String)
                {
                    location = venueProp.GetString();
                    if (location != null) location = location.Trim();
                }

                var ev = new EventModel
                {
                    title = title.Trim(),
                    description = description,
                    city = city.Trim(),
                    time = time,
                    eventDate = DateOnly.FromDateTime(start.Value),
                    location = location
                };

                if (!string.IsNullOrEmpty(slug))
                {
                    try
                    {
                        string detailUrl = $"{BaseUrl}?action=event&slug={Uri.EscapeDataString(slug)}";
                        string detailJson = await http.GetStringAsync(detailUrl);

                        using var detailDoc = JsonDocument.Parse(detailJson);
                        if (detailDoc.RootElement.TryGetProperty("data", out var detailData) &&
                            detailData.TryGetProperty("venue", out var detailVenue) &&
                            detailVenue.ValueKind == JsonValueKind.Object)
                        {
                            if (detailVenue.TryGetProperty("address", out var addrProp) &&
                                addrProp.ValueKind == JsonValueKind.String)
                            {
                                string? addr = addrProp.GetString();
                                if (!string.IsNullOrWhiteSpace(addr))
                                {
                                    ev.address = addr.Trim();
                                }
                            }

                            if (detailVenue.TryGetProperty("latitude", out var latProp) &&
                                detailVenue.TryGetProperty("longitude", out var lonProp))
                            {
                                bool okLat = double.TryParse(latProp.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat);
                                bool okLon = double.TryParse(lonProp.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon);
                                if (okLat && okLon)
                                {
                                    ev.latitude = lat;
                                    ev.longitude = lon;
                                }
                            }
                        }
                    }
                    catch {}

                    await Task.Delay(300);
                }

                scrapedEvents.Add(ev);
                added++;
            }

            Console.WriteLine($"AmBilet page {page}: {added} added");
            await Task.Delay(500);
        }

        return scrapedEvents;
    }
}