using OpenStudyKit.Collectors;

namespace OpenStudyKit.Processing;

public interface IEventProcessor
{
    string Id { get; }

    // TODO: implement processors here for classification, aggregation, statistics, or conversion.
    // Keep raw acquisition and option enforcement in Collectors; process only collected events.
    IEnumerable<CollectorEvent> Process(IEnumerable<CollectorEvent> events);
}
