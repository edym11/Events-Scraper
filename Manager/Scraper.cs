using WebScraper.Interfaces;
using WebScraper.Models;

namespace WebScraper.Manager;

public class Scraper
{
    bool IsFinished = false;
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
        List<EventModel> eventModels = new List<EventModel>();
        while(scrapers.Count > 0)
        {
            IScraper scraper = scrapers.Dequeue();
            List<EventModel> list = await scraper.ScrapeEvents(dateTime, daysToScrape);
            eventModels.AddRange(list);
        } 
        IsFinished = true;
        return eventModels;
    }
}
