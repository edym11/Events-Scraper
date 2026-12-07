using System.Diagnostics.Tracing;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using WebScraper.Manager;
using WebScraper.Models;
using WebScraper.Scrapers;


int daysToScrape = 3;
DateTime startDate = DateTime.Today;

Scraper scraper = new Scraper(startDate, daysToScrape);
scraper.AddSite(new ZileSiNoptiScraper());
scraper.AddSite(new IaBiletScraper());
scraper.AddSite(new AmBiletScraper());
scraper.AddSite(new EntertixScraper());

List<EventModel> scrapedEvents = await scraper.Loop();

LocationExtraction locationExtraction = new LocationExtraction();
scrapedEvents = await locationExtraction.getExactCoordinates(scrapedEvents);

var options = new System.Text.Json.JsonSerializerOptions{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};
string finalJson = System.Text.Json.JsonSerializer.Serialize(scrapedEvents, options);
string filePath = "events.json";

await System.IO.File.WriteAllTextAsync(filePath, finalJson);

// Console.WriteLine(finalJson);