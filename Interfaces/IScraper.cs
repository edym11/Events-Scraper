using WebScraper.Models;

namespace WebScraper.Interfaces;

public interface IScraper
{
    public Task<List<EventModel>> ScrapeEvents(DateTime startDate, int daysToScrape);
}
