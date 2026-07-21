using Azure.Messaging.ServiceBus;
using AzureJobScheduler.Web.Hosting;
using AzureJobScheduler.Web.Scheduling;
using AzureJobScheduler.Web.Scheduling.AzureServiceBus;
using AzureJobScheduler.Web.Scheduling.TickerQ;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using TickerQ.Utilities.Entities;
using TickerQ.Utilities.Interfaces.Managers;

namespace AzureJobScheduler.Tests;

public sealed class SchedulingRegistrationTests
{
    [Fact]
    public void Azure_provider_registers_only_the_Azure_adapter()
    {
        var builder = CreateBuilder("AzureServiceBus");
        builder.AddSchedulerServices();

        var scheduler = Assert.Single(
            builder.Services,
            descriptor => descriptor.ServiceType == typeof(IJobTriggerScheduler));
        Assert.Equal(typeof(AzureServiceBusJobTriggerScheduler), scheduler.ImplementationType);
        Assert.Contains(builder.Services, descriptor => descriptor.ServiceType == typeof(ServiceBusClient));
        Assert.DoesNotContain(builder.Services,
            descriptor => descriptor.ServiceType == typeof(ITimeTickerManager<TimeTickerEntity>));
    }

    [Fact]
    public void TickerQ_provider_registers_only_the_TickerQ_adapter()
    {
        var builder = CreateBuilder("TickerQ");
        builder.AddSchedulerServices();

        var scheduler = Assert.Single(
            builder.Services,
            descriptor => descriptor.ServiceType == typeof(IJobTriggerScheduler));
        Assert.Equal(typeof(TickerQJobTriggerScheduler), scheduler.ImplementationType);
        Assert.Contains(builder.Services,
            descriptor => descriptor.ServiceType == typeof(ITimeTickerManager<TimeTickerEntity>));
        Assert.DoesNotContain(builder.Services, descriptor => descriptor.ServiceType == typeof(ServiceBusClient));
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("1")]
    public void Unknown_provider_fails_registration(string provider)
    {
        var builder = CreateBuilder(provider);

        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddSchedulerServices());
        Assert.Contains("Scheduling:Provider", exception.Message);
    }

    [Fact]
    public void Missing_provider_section_fails_registration()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SchedulerDatabase"] = "Data Source=:memory:"
        });

        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddSchedulerServices());
        Assert.Contains("Scheduling", exception.Message);
    }

    [Theory]
    [InlineData("azure-service-bus:12345", 12345L)]
    [InlineData("12345", 12345L)]
    public void Azure_adapter_parses_current_and_legacy_handles(string triggerId, long expected)
    {
        Assert.True(AzureServiceBusJobTriggerScheduler.TryParseSequenceNumber(triggerId, out var sequenceNumber));
        Assert.Equal(expected, sequenceNumber);
    }

    [Fact]
    public void Adapters_ignore_foreign_handles()
    {
        Assert.False(AzureServiceBusJobTriggerScheduler.TryParseSequenceNumber(
            "tickerq:62e1ba9bd95643ae92505e4e82ca26a8", out _));
        Assert.False(TickerQJobTriggerScheduler.TryParseTickerId("azure-service-bus:123", out _));
    }

    private static WebApplicationBuilder CreateBuilder(string provider)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SchedulerDatabase"] = "Data Source=:memory:",
            ["Scheduling:Provider"] = provider,
            ["ServiceBus:ConnectionString"] =
                "Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=test;UseDevelopmentEmulator=true;",
            ["ServiceBus:QueueName"] = "scheduled-jobs"
        });
        return builder;
    }
}
