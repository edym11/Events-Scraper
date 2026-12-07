using System.Globalization;
using System.Net;
using AngleSharp;
using WebScraper.Interfaces;
using WebScraper.Models;

namespace WebScraper.Scrapers;

public class EntertixScraper : IScraper
{
    private const string ListUrl = "https://www.entertix.ro/evenimente";
    private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

    public EntertixScraper()
    {
        http.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        http.DefaultRequestHeaders.Add("Accept-Language", "ro-RO,ro;q=0.9,en;q=0.8");
    }

    public async Task<List<EventModel>> ScrapeEvents(DateTime startDate, int daysToScrape)
    {
        Console.WriteLine("Now from Entertix");
        var scrapedEvents = new List<EventModel>();
        if (daysToScrape <= 0) return scrapedEvents;

        DateTime rangeStart = startDate.Date;
        DateTime rangeEnd = rangeStart.AddDays(daysToScrape);
        var seen = new HashSet<string>();

        string html;
        try
        {
            html = await http.GetStringAsync(ListUrl);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Entertix list error: {ex.Message}");
            return scrapedEvents;
        }

        var context = BrowsingContext.New(Configuration.Default);
        var document = await context.OpenAsync(req => req.Content(html));
        var cards = document.QuerySelectorAll("a.eventitem");

        string[] dateFormats = { "d MMMM yyyy", "d MMM yyyy", "d MMM yy" };

        foreach (var card in cards)
        {
            string? href = card.GetAttribute("href");
            if (string.IsNullOrEmpty(href)) continue;

            var titleEl = card.QuerySelector(".eventitemtitle");
            if (titleEl == null) continue;
            string title = WebUtility.HtmlDecode(titleEl.TextContent).Trim();
            if (title.Length == 0) continue;

            string cardVenue = "";
            var venueEl = card.QuerySelector(".venue");
            if (venueEl != null)
            {
                cardVenue = venueEl.TextContent.Trim();
            }

            var cardDateEl = card.QuerySelector(".date");
            if (cardDateEl != null)
            {
                string cardDateText = cardDateEl.TextContent.Trim();
                if (DateTime.TryParseExact(cardDateText, dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var quickDate))
                {
                    if (quickDate < rangeStart || quickDate >= rangeEnd)
                    {
                        continue;
                    }
                }
            }

            if (!seen.Add(href)) continue;

            string detailHtml;
            try
            {
                detailHtml = await http.GetStringAsync(href);
            }
            catch
            {
                continue;
            }

            var detailDoc = await context.OpenAsync(req => req.Content(detailHtml));

            DateTime? evStart = null;
            DateTime? evEnd = null;
            string? time = null;
            string? venue = null;
            string city = "Cluj-Napoca";

            foreach (var row in detailDoc.QuerySelectorAll(".epmenurow"))
            {
                string rowText = row.TextContent.Trim();

                if (row.QuerySelector(".fa-calendar") != null)
                {
                    string[] parts = rowText.Split(" - ", StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 1)
                    {
                        if (DateTime.TryParseExact(parts[0].Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var singleDt))
                        {
                            evStart = singleDt;
                            evEnd = singleDt;
                        }
                    }
                    else if (parts.Length == 2)
                    {
                        if (DateTime.TryParseExact(parts[1].Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endDt))
                        {
                            evEnd = endDt;
                            string startPart = parts[0].Trim();
                            if (DateTime.TryParseExact(startPart, dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDt))
                            {
                                evStart = startDt;
                            }
                            else if (DateTime.TryParseExact($"{startPart} {endDt.Year}", dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var sameYearStart))
                            {
                                evStart = sameYearStart;
                            }
                        }
                    }
                }
                else if (row.QuerySelector(".fa-clock-o") != null)
                {
                    if (rowText.StartsWith("Event hour", StringComparison.OrdinalIgnoreCase))
                    {
                        string hourText = rowText.Substring("Event hour".Length).Trim();
                        if (hourText.Length > 0)
                        {
                            time = hourText;
                        }
                    }
                }
                else if (row.QuerySelector(".fa-map-marker") != null)
                {
                    if (rowText.Length > 0)
                    {
                        venue = WebUtility.HtmlDecode(rowText);
                    }
                }
                else if (row.QuerySelector(".fa-globe") != null)
                {
                    if (rowText.Length > 0)
                    {
                        city = WebUtility.HtmlDecode(rowText);
                    }
                }
            }

            if (evStart == null) continue;
            if (evEnd == null || evEnd < evStart.Value) evEnd = evStart.Value;

            if (evEnd.Value < rangeStart || evStart.Value >= rangeEnd)
            {
                await Task.Delay(300);
                continue;
            }

            string? description = null;
            var contentEl = detailDoc.QuerySelector(".epcontent");
            if (contentEl != null)
            {
                var heading = contentEl.QuerySelector(".epcontentitle");
                if (heading != null) heading.Remove();

                string decoded = WebUtility.HtmlDecode(contentEl.TextContent);
                string[] words = decoded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                {
                    description = string.Join(" ", words);
                }
            }

            scrapedEvents.Add(new EventModel
            {
                title = title,
                description = description,
                city = city,
                time = time,
                eventDate = DateOnly.FromDateTime(evStart.Value),
                location = venue
            });

            await Task.Delay(300);
        }

        Console.WriteLine($"Entertix: {scrapedEvents.Count}");
        return scrapedEvents;
    }
}