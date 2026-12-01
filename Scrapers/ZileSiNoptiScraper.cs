using WebScraper.Interfaces;
using WebScraper.Models;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using System.Text.Json;
using System.Globalization;

namespace WebScraper.Scrapers;

public class ZileSiNoptiScraper : IScraper
{
    public async Task<List<EventModel>> ScrapeEvents(DateTime startDate, int daysToScrape)
    {
        Console.WriteLine("Now from zile si nopti");
        var context = BrowsingContext.New(Configuration.Default.WithDefaultLoader());

        var scrapedEvents = new List<EventModel>();

        for(int i = 0; i < daysToScrape; i++)
        {
            DateTime targetDate = startDate.AddDays(i);
            string dateFormated = targetDate.ToString("yyyy-MM-dd");
            Console.WriteLine($"Date: {dateFormated} has the following events:\n");

            string siteUrl = $"https://zilesinopti.ro/evenimente-romania/?zi={dateFormated}";
            var documentZileSiNopti = await context.OpenAsync(siteUrl);

            var seen = new HashSet<string>();

            var eventCards = documentZileSiNopti.QuerySelectorAll(".kzn-sw-item");
            foreach(var card in eventCards)
            {
                var title = card.QuerySelector(".kzn-sw-item-titlu a")?.TextContent.Trim();
                var city = card.QuerySelector(".kzn-sw-item-textsus")?.TextContent.Trim();
                var time = card.QuerySelector(".kzn-one-event-date")?.TextContent.Trim();
                var location = card.QuerySelector(".kzn-sw-item-adresa a")?.TextContent.Trim();
            
                if (!string.IsNullOrEmpty(title))
                {
                    // int index = title.IndexOf("@");
                    // if(index >= 0)
                    // {
                    //     title = title.Substring(0, index);
                    // }
                
                    // Console.WriteLine($"Title: {title}");
                    // Console.WriteLine($"City: {city}");
                    // Console.WriteLine($"Time: {time}");
                    // Console.WriteLine($"Location: {location}");
                    
                    
                    var eventUrl = card.QuerySelector(".kzn-sw-item-titlu a")?.GetAttribute("href");
                    if (!string.IsNullOrEmpty(eventUrl) && seen.Add(eventUrl))
                    {
                        try
                        {
                            var document1 = await context.OpenAsync(eventUrl);
                            
                            var paragraphs = document1.QuerySelectorAll("#kzn-continut-articol p");
                            var description = string.Join("\n\n", paragraphs.Select(p => p.TextContent.Trim()));
                            description = description.Replace("\u00A0", " ");

                            // Console.WriteLine($"Description: {description}");

                            var newEvent = new EventModel
                            {
                                title = title,
                                description = description,
                                city = city,
                                time = time,
                                eventDate = DateOnly.FromDateTime(targetDate),
                                location = location
                            };

                            foreach(var script in document1.QuerySelectorAll("script[type='application/ld+json']"))
                            {
                                try
                                {
                                    using var json = JsonDocument.Parse(script.TextContent);
                                    var root = json.RootElement;

                                    if(!root.TryGetProperty("@graph", out var graph) || graph.ValueKind != JsonValueKind.Array)
                                    {
                                        continue;
                                    }

                                    foreach (var node in graph.EnumerateArray())
                                    {
                                        if (!node.TryGetProperty("location", out var locProp))
                                        {
                                            continue;
                                        }

                                        if(locProp.TryGetProperty("address", out var addrProp) 
                                        && addrProp.TryGetProperty("streetAddress", out var streetProp))
                                        {
                                            string? street = streetProp.GetString();
                                            if (!string.IsNullOrWhiteSpace(street))
                                            {
                                                newEvent.address = street.Trim();
                                            }
                                        }

                                        if(locProp.TryGetProperty("geo", out var geoProp)
                                        && geoProp.TryGetProperty("latitude", out var latProp)
                                        && geoProp.TryGetProperty("longitude", out var lonProp))
                                        {
                                            bool okLat = double.TryParse(latProp.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat);
                                            bool okLon = double.TryParse(lonProp.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon);

                                            if(okLat && okLon)
                                            {
                                                newEvent.latitude = lat;
                                                newEvent.longitude = lon;
                                            }
                                        }
                                    }
                                }
                                catch {}
                            }
                            scrapedEvents.Add(newEvent);
                            await Task.Delay(500);
                        }
                        catch(Exception ex)
                        {
                            Console.WriteLine($"Encountered exception: {ex.Message}");
                        }
                    }
                    // var description = card.QuerySelector("kzn-continut-articol")?.TextContent;
                    // Console.WriteLine($"Description: {description}");
                    // Console.WriteLine("\n");
                }
            }

            await Task.Delay(1000);
        }

        return scrapedEvents;
    }
}
