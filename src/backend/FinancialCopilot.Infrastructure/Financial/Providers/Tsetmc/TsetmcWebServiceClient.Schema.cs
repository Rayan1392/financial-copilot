using System.Data;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

public sealed partial class TsetmcWebServiceClient : ITsetmcResponseSchemaClient
{
    public async Task<IReadOnlyList<string>> GetResponseColumnsAsync(string method, byte flow, CancellationToken cancellationToken)
    {
        if (!ITsetmcResponseSchemaClient.SupportedMethods.Contains(method))
            throw new ArgumentOutOfRangeException(nameof(method), method, "Unsupported TSETMC method for a column listing.");
        if (_options.DerivativeInstrumentFlows.Contains(flow))
            throw new ArgumentOutOfRangeException(nameof(flow), flow, "Derivative flows are not listed (response too large).");

        var ds = await InvokeAsync(method, BuildEnvelope(method, $"<Flow>{flow}</Flow>"), cancellationToken);
        return ColumnNames(ds);
    }

    /// <summary>Distinct column names over every table of the response, in first-seen order.</summary>
    internal static IReadOnlyList<string> ColumnNames(DataSet ds)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (DataTable table in ds.Tables)
        {
            foreach (DataColumn column in table.Columns)
            {
                if (seen.Add(column.ColumnName))
                    names.Add(column.ColumnName);
            }
        }

        return names;
    }
}
