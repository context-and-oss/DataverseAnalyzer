using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DataverseAnalyzer.Tests;

public sealed class QueryExpressionColumnNameAnalyzerTests
{
    private const string QueryTypes = """
        namespace Microsoft.Xrm.Sdk.Query
        {
            public enum ConditionOperator { Equal, In }
            public enum OrderType { Ascending }
            public enum JoinOperator { Inner }

            public sealed class QueryExpression(string entityName)
            {
                public ColumnSet ColumnSet { get; set; }
                public FilterExpression Criteria { get; } = new();
                public void AddOrder(string attributeName, OrderType orderType) { }
                public LinkEntity AddLink(string linkToEntityName, string linkFromAttributeName, string linkToAttributeName) => new();
            }

            public sealed class ColumnSet
            {
                public ColumnSet(params string[] columns) { }
                public ColumnSet(bool allColumns) { }
                public void AddColumn(string column) { }
                public void AddColumns(params string[] columns) { }
            }

            public sealed class FilterExpression
            {
                public void AddCondition(string attributeName, ConditionOperator conditionOperator, params object[] values) { }
                public void AddCondition(string entityName, string attributeName, ConditionOperator conditionOperator, params object[] values) { }
            }

            public sealed class ConditionExpression
            {
                public ConditionExpression() { }
                public ConditionExpression(string attributeName, ConditionOperator conditionOperator, object value) { }
                public string AttributeName { get; set; }
            }

            public sealed class OrderExpression(string attributeName, OrderType orderType, string alias)
            {
                public string AttributeName { get; set; }
            }

            public sealed class LinkEntity
            {
                public LinkEntity() { }
                public LinkEntity(string linkFromEntityName, string linkToEntityName, string linkFromAttributeName, string linkToAttributeName, JoinOperator joinOperator) { }
                public string LinkToAttributeName { get; set; }
                public string EntityAlias { get; set; }
            }
        }

        namespace OtherNamespace
        {
            public sealed class ColumnSet(params string[] columns)
            {
                public void AddColumn(string column) { }
            }

            public sealed class FilterExpression
            {
                public void AddCondition(string attributeName, Microsoft.Xrm.Sdk.Query.ConditionOperator conditionOperator, params object[] values) { }
            }
        }
        """;

    [Theory]
    [InlineData("var localQuery = new QueryExpression(\"account\") { ColumnSet = new ColumnSet(\"name\", \"number\") };", "\"name\"|\"number\"")]
    [InlineData("ColumnSet columns = new(\"name\");", "\"name\"")]
    [InlineData("var columns = new ColumnSet(); columns.AddColumn(\"name\"); columns.AddColumns(new[] { \"number\", runtimeAttribute });", "\"name\"|\"number\"")]
    [InlineData("query.Criteria.AddCondition(\"name\", ConditionOperator.Equal, \"Acme\");", "\"name\"")]
    [InlineData("query.Criteria.AddCondition(conditionOperator: ConditionOperator.In, entityName: \"alias\", attributeName: \"name\", values: new object[] { \"Acme\" });", "\"name\"")]
    [InlineData("var condition = new ConditionExpression(\"name\", ConditionOperator.Equal, \"Acme\"); condition.AttributeName = \"number\";", "\"name\"|\"number\"")]
    [InlineData("var condition = new ConditionExpression { AttributeName = \"name\" };", "\"name\"")]
    [InlineData("query.AddOrder(\"name\", OrderType.Ascending); var order = new OrderExpression(\"number\", OrderType.Ascending, \"alias\");", "\"name\"|\"number\"")]
    [InlineData("query.AddLink(\"contact\", \"accountid\", \"parentcustomerid\");", "\"accountid\"|\"parentcustomerid\"")]
    [InlineData("var link = new LinkEntity(\"account\", \"contact\", \"accountid\", \"parentcustomerid\", JoinOperator.Inner) { EntityAlias = \"contact\", LinkToAttributeName = \"contactid\" };", "\"accountid\"|\"parentcustomerid\"|\"contactid\"")]
    [InlineData("const string attribute = \"name\"; query.ColumnSet = new ColumnSet(attribute, \"account\" + \"number\");", "attribute|\"account\" + \"number\"")]
    public async Task ReportsOnlyHardCodedColumnNames(string body, string expectedExpressions)
    {
        ArgumentNullException.ThrowIfNull(expectedExpressions);

        var diagnostics = await GetDiagnosticsAsync(body);

        Assert.All(diagnostics, diagnostic => Assert.Equal("CT0014", diagnostic.Id));
        Assert.Equal(expectedExpressions.Split('|'), diagnostics.Select(diagnostic =>
            diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)));
    }

    [Fact]
    public async Task DiagnosticSuggestsTheGeneratedEntityMethod()
    {
        var diagnostics = await GetDiagnosticsAsync("query.ColumnSet = new ColumnSet(\"name\");");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Contains("Account.GetColumnName(account => account.Name)", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("query.ColumnSet = new ColumnSet(Account.GetColumnName(account => account.Name));")]
    [InlineData("query.Criteria.AddCondition(Account.GetColumnName(account => account.Name), ConditionOperator.Equal, \"Acme\");")]
    [InlineData("query.ColumnSet = new ColumnSet(true); query.Criteria.AddCondition(runtimeAttribute, ConditionOperator.Equal, \"Acme\");")]
    [InlineData("var columns = new OtherNamespace.ColumnSet(\"name\"); columns.AddColumn(\"name\"); new OtherNamespace.FilterExpression().AddCondition(\"name\", ConditionOperator.Equal, \"Acme\");")]
    public async Task DoesNotReportNonColumnStringsOrComputedColumnNames(string body)
    {
        Assert.Empty(await GetDiagnosticsAsync(body));
    }

    private static async Task<Diagnostic[]> GetDiagnosticsAsync(string body)
    {
        var source = $$"""
            #nullable enable
            using Microsoft.Xrm.Sdk.Query;

            sealed class Account
            {
                public string? Name { get; set; }
                public static string GetColumnName(System.Linq.Expressions.Expression<System.Func<Account, object?>> column) => "name";
            }

            sealed class Example
            {
                public void Run(QueryExpression query, string runtimeAttribute)
                {
                    {{body}}
                }
            }
            """ + QueryTypes;

        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [syntaxTree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location), MetadataReference.CreateFromFile(typeof(System.Linq.Expressions.Expression).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilationWithAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new QueryExpressionColumnNameAnalyzer()));
        var diagnostics = await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync();
        return diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start).ToArray();
    }
}