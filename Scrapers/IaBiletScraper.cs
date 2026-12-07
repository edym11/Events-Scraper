using System.Globalization;
using System.Net;
using System.Text.Json;
using AngleSharp;
using AngleSharp.Dom;
using WebScraper.Interfaces;
using WebScraper.Models;

namespace WebScraper.Scrapers;

public class IaBiletScraper : IScraper
{
    private const string BaseUrl = "https://www.iabilet.ro";

    private static readonly HttpClient http = CreateClient();

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ian"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["mai"] = 5, ["iun"] = 6,
        ["iul"] = 7, ["aug"] = 8, ["sep"] = 9, ["oct"] = 10, ["nov"] = 11, ["dec"] = 12
    };

    private static HttpClient CreateClient()
    {
        var c = new HttpClient();
        c.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        c.DefaultRequestHeaders.Add("Accept-Language", "ro-RO,ro;q=0.9,en;q=0.8");
        return c;
    }

    public async Task<List<EventModel>> ScrapeEvents(DateTime startDate, int daysToScrape)
    {
        Console.WriteLine("Now from Ia bilet");
        var context = BrowsingContext.New(Configuration.Default);

        var scrapedEvents = new List<EventModel>();
        var seen = new HashSet<string>();

        DateTime rangeStart = startDate.Date;
        DateTime rangeEnd = rangeStart.AddDays(daysToScrape); 

        const int maxPages = 15;
        for (int page = 1; page <= maxPages; page++)
        {
            // var response = await http.GetAsync($"{BaseUrl}/bilete-in-cluj-napoca/?filtersSubmitted=1&sort=soonest&date_from={rangeStart:yyyy-MM-dd}&date_to={rangeEnd.AddDays(-1):yyyy-MM-dd}&page={page}");
            var response = await http.GetAsync($"{BaseUrl}/cauta/?filtersSubmitted=1&sort=soonest&date_from={rangeStart:yyyy-MM-dd}&date_to={rangeEnd.AddDays(-1):yyyy-MM-dd}&page={page}");
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"IaBilet: {response.StatusCode}");
                break;
            }

            string html = await response.Content.ReadAsStringAsync();
            var document = await context.OpenAsync(req => req.Content(html));

            var items = document.QuerySelectorAll("div[data-event-list='item']");
            if (items.Length == 0)
            {
                Console.WriteLine($"IaBilet: no event found for page {page}");
                break;
            }

            int added = 0;

            foreach (var item in items)
            {
                var parsed = ParseItem(item, rangeStart.Year);
                if (parsed == null) continue;

                var (ev, start, end) = parsed.Value;
                if (end < rangeStart || start >= rangeEnd) continue;

                string key;
                var link = item.QuerySelector(".title a");
                if (link != null && link.GetAttribute("href") != null)
                {
                    key = link.GetAttribute("href")!;
                }
                else
                {
                    key = ev.title + ev.time;
                }

                if (seen.Add(key))
                {
                    if (link != null)
                    {
                        string? href = link.GetAttribute("href");
                        if (href != null)
                        {
                            await FillEventDetailsAsync(context, ev, href);
                            await Task.Delay(300);
                        }
                    }
                    scrapedEvents.Add(ev);
                    added++;
                }
            }

            Console.WriteLine($"IaBilet page {page}: {items.Length} items, {added} added");

            if (document.QuerySelector("a.btn-more") == null) break;   

            await Task.Delay(1000);
        }

        return scrapedEvents;
    }

    private static (EventModel ev, DateTime start, DateTime end)? ParseItem(IElement item, int year)
    {
        if (item.ClassList.Contains("event-cancelled")) return null;

        var titleEl = item.QuerySelector(".title a");
        if (titleEl == null) return null;

        string title = titleEl.TextContent.Trim();
        if (title.Length == 0) return null;

        DateTime? start = ParseDate(item.QuerySelector(".date-start"), year);
        if (start == null) return null;

        DateTime? parsedEnd = ParseDate(item.QuerySelector(".date-end"), start.Value.Year);
        DateTime end;
        if (parsedEnd != null)
        {
            end = parsedEnd.Value;
        }
        else
        {
            end = start.Value;
        }

        if (end < start.Value)
        {
            end = start.Value;
        }

        string? venue = null;
        // string city = "Cluj-Napoca";
        string? city = null;
        var venueLinks = item.QuerySelectorAll(".location a.venue");

        if (venueLinks.Length > 0)
        {
            venue = venueLinks[0].TextContent.Trim();
        }
        if (venueLinks.Length > 1)
        {
            city = venueLinks[1].TextContent.Trim();
        }

        string? description = null;
        var descEl = item.QuerySelector(".main-info > div:not([class])");
        if (descEl != null)
        {
            string raw = WebUtility.HtmlDecode(descEl.TextContent);
            string[] words = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0)
            {
                description = string.Join(" ", words);
            }
        }

        var ev = new EventModel
        {
            title = title,
            description = description,
            city = city,
            time = null,
            eventDate = DateOnly.FromDateTime(start.Value),
            location = venue
        };

        return (ev, start.Value, end);
    }


    private static DateTime? ParseDate(IElement? block, int defaultYear)
    {
        if (block == null) return null;

        var dayEl = block.QuerySelector(".date-day");
        var monthEl = block.QuerySelector(".date-month");
        if (dayEl == null || monthEl == null) return null;

        string dayText = dayEl.TextContent.Trim();
        bool isValidDay = int.TryParse(dayText, out int day);
        if (!isValidDay)
        {
            return null;
        }

        string monthText = monthEl.TextContent.Trim().TrimEnd('.');
        if (!Months.ContainsKey(monthText))
        {
            return null;
        }
        int month = Months[monthText];

        int year = defaultYear;
        var yearEl = block.QuerySelector(".date-year"); 
        if (yearEl != null && int.TryParse(yearEl.TextContent.Trim().TrimStart('\''), out int y))
        {
            if (y < 100)
            {
                year = 2000 + y;
            }
            else
            {
                year = y;
            }
        }

        if (day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        return new DateTime(year, month, day);
    }

    private static async Task FillEventDetailsAsync(IBrowsingContext context, EventModel ev, string href)
    {
        try
        {
            string fullUrl;
            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                fullUrl = href;
            }
            else
            {
                fullUrl = BaseUrl + href;
            }

            string html = await http.GetStringAsync(fullUrl);
            var doc = await context.OpenAsync(req => req.Content(html));

            foreach (var script in doc.QuerySelectorAll("script[type='application/ld+json']"))
            {
                using var json = JsonDocument.Parse(script.TextContent);
                var root = json.RootElement;

                if (root.TryGetProperty("startDate", out var sdProp))
                {
                    string? sd = sdProp.GetString();
                    if (!string.IsNullOrEmpty(sd) && sd.Contains('T'))
                    {
                        bool ok = DateTimeOffset.TryParse(sd, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto);
                        
                        if (ok)
                        {
                            ev.time = dto.ToString("HH:mm");
                        }
                    }
                }

                if(root.TryGetProperty("location", out var locProp) && locProp.TryGetProperty("address", out var addrProp))
                {
                    if(addrProp.TryGetProperty("streetAddress", out var streetProp))
                    {
                        string? street = streetProp.GetString();
                        if (!string.IsNullOrWhiteSpace(street))
                        {
                            ev.address = street.Trim();    
                        }
                    }
                    if (addrProp.TryGetProperty("addressLocality", out var cityProp))
                    {
                        string? locality = cityProp.GetString();
                        if (!string.IsNullOrWhiteSpace(locality))
                        {
                            ev.city = locality.Trim();
                        }
                    }
                }
                
                if (root.TryGetProperty("description", out var descProp))
                {
                    string? rawDesc = descProp.GetString();
                    if (!string.IsNullOrWhiteSpace(rawDesc))
                    {
                        string decoded = WebUtility.HtmlDecode(rawDesc);
                        string[] words = decoded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        if (words.Length > 0)
                        {
                            ev.description = string.Join(" ", words);
                        }
                    }
                }
            }
        }
        catch {}
    }
}