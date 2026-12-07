using System.Text;
using WebScraper.Interfaces;
using WebScraper.Models;

namespace WebScraper.Manager;

using System.Globalization;

using System.Text;

public class Scraper
{
    DateTime dateTime; 
    int daysToScrape;
    Queue<IScraper> scrapers = [];
    public Scraper(DateTime startDate, int days)
    {
        dateTime = startDate;
        daysToScrape = days;
    }
    public void AddSite(IScraper scraper)
    {
        scrapers.Enqueue(scraper);
    }
    public async Task<List<EventModel>> Loop()
    {
        Dictionary<string, EventModel> seenEvents = new Dictionary<string, EventModel>();
        List<EventModel> eventModels = new List<EventModel>();

        while(scrapers.Count > 0)
        {
            IScraper scraper = scrapers.Dequeue();
            List<EventModel> list = await scraper.ScrapeEvents(dateTime, daysToScrape);
            // eventModels.AddRange(list);
            foreach(EventModel ev in list)
            {
                string city = "";
                if(ev.city != null)
                {
                    city = string.Concat(ev.city.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit));
                }

                string location = "";
                if(ev.location != null)
                {
                    location = string.Concat(ev.location.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit));
                }

                string time = "";
                if(ev.time != null)
                {
                    if(TimeOnly.TryParse(ev.time.Trim(), CultureInfo.InvariantCulture, out var parsedTime))
                    {
                        if(parsedTime != TimeOnly.MinValue)
                        {
                            time = parsedTime.ToString("HH:mm");
                            if(time == "00:00")
                            {
                                time = "";
                            }
                        } 
                    }
                    else
                    {
                        time = ev.time.Trim();
                    }
                }

                string key = $"{city}|{ev.eventDate:yyyy-MM-dd}|{time}|{location}";
                if(time.Length == 0)
                {
                    string title = string.Concat(ev.title.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit));
                    key = $"{key}|{title}";
                }
                if (seenEvents.TryGetValue(key, out var existing))
                {
                    if (string.IsNullOrWhiteSpace(existing.description) && !string.IsNullOrWhiteSpace(ev.description))
                    {
                        existing.description = ev.description;
                    }
                    else if (existing.description != null && ev.description != null && ev.description.Length > existing.description.Length)
                    {
                        existing.description = ev.description;
                    }

                    if (string.IsNullOrWhiteSpace(existing.address) && !string.IsNullOrWhiteSpace(ev.address))
                    {
                        existing.address = ev.address;
                    }

                    if ((string.IsNullOrWhiteSpace(existing.time) || existing.time == "0:00") &&
                        !string.IsNullOrWhiteSpace(ev.time) && ev.time != "0:00")
                    {
                        existing.time = ev.time;
                    }

                    if (existing.latitude == 0 && existing.longitude == 0 && (ev.latitude != 0 || ev.longitude != 0))
                    {
                        existing.latitude = ev.latitude;
                        existing.longitude = ev.longitude;
                    }
                }
                else
                {
                    seenEvents[key] = ev;
                    eventModels.Add(ev);
                }
            }
        } 
        return eventModels;
    }
}
