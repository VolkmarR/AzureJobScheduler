using TickerQ.Utilities.Base;
using TickerQ.Utilities.Interfaces;

namespace AzureJobScheduler.Web.Scheduling.TickerQ;

internal sealed class TickerQJobTriggerFunction(JobTriggerHandler handler) : ITickerFunction<JobTrigger>
{
    public async Task ExecuteAsync(
        TickerFunctionContext<JobTrigger> context,
        CancellationToken cancellationToken = default) =>
        await handler.HandleAsync(context.Request, cancellationToken);
}
