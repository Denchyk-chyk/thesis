using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Preprocessing;

public sealed class PreprocessingPipeline : IPreprocessingPipeline
{
    private readonly IFilteringService filteringService;
    private readonly IReadOnlyDictionary<Domain.Preprocessing.NullHandlingMode, INullHandlingStrategy> nullStrategies;
    private readonly IReadOnlyDictionary<Domain.Preprocessing.NormalizationMode, INormalizationStrategy> normalizationStrategies;
    private readonly IBinnedAggregationStrategy binnedAggregationStrategy;

    public PreprocessingPipeline(
        IFilteringService filteringService,
        IEnumerable<INullHandlingStrategy> nullStrategies,
        IEnumerable<INormalizationStrategy> normalizationStrategies,
        IBinnedAggregationStrategy binnedAggregationStrategy)
    {
        this.filteringService = filteringService;
        this.nullStrategies = nullStrategies.ToDictionary(strategy => strategy.Mode);
        this.normalizationStrategies = normalizationStrategies.ToDictionary(strategy => strategy.Mode);
        this.binnedAggregationStrategy = binnedAggregationStrategy;
    }

    public async Task<IReadOnlyCollection<DatasetRecord>> ProcessAsync(
        IReadOnlyCollection<DatasetRecord> records,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        if (!nullStrategies.TryGetValue(options.NullHandlingMode, out var nullStrategy))
        {
            throw new NotSupportedException($"Null handling mode '{options.NullHandlingMode}' is not supported.");
        }

        if (!normalizationStrategies.TryGetValue(options.NormalizationMode, out var normalizationStrategy))
        {
            throw new NotSupportedException($"Normalization mode '{options.NormalizationMode}' is not supported.");
        }

        var filtered = await filteringService.ApplyAsync(records, options.Filters, cancellationToken);
        var withoutNulls = await nullStrategy.ApplyAsync(filtered, cancellationToken);
        var normalized = await normalizationStrategy.ApplyAsync(
            withoutNulls,
            [options.YAxisColumn],
            cancellationToken);

        return await binnedAggregationStrategy.AggregateAsync(
            normalized,
            options.XAxisColumn,
            options.YAxisColumn,
            options.BinSize,
            cancellationToken);
    }
}
