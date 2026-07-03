using System.Diagnostics.Metrics;
using CagDemo.Infrastructure;
using Xunit;

namespace CagDemo.Tests.Infrastructure;

public class MetricsRecorderTests
{
    [Fact]
    public void RecordSemanticLookup_Emits_Measurement_On_The_Semantic_Instrument()
    {
        long captured = 0;
        bool usedTagSeen = false;

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == Telemetry.MeterName && instrument.Name == "cagdemo.semantic.lookups")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            captured += measurement;
            foreach (var tag in tags)
            {
                if (tag.Key == "used")
                {
                    usedTagSeen = true;
                }
            }
        });
        listener.Start();

        IMetricsRecorder recorder = new MetricsRecorder();
        recorder.RecordSemanticLookup(0.94, used: true);

        listener.Dispose();

        Assert.Equal(1, captured);
        Assert.True(usedTagSeen);
    }
}
