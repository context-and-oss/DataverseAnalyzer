using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DataverseAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueryExpressionColumnNameAnalyzer : DiagnosticAnalyzer
{
    private const string QueryNamespace = "Microsoft.Xrm.Sdk.Query";

    private static readonly Lazy<DiagnosticDescriptor> LazyRule = new(() => new DiagnosticDescriptor(
        "CT0014",
        Resources.CT0014_Title,
        Resources.CT0014_MessageFormat,
        "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Resources.CT0014_Description));

    public static DiagnosticDescriptor Rule => LazyRule.Value;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeArgument, OperationKind.Argument);
        context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
    }

    private static void AnalyzeArgument(OperationAnalysisContext context)
    {
        var argument = (IArgumentOperation)context.Operation;
        if (argument.Parameter is { ContainingSymbol: IMethodSymbol method } parameter && IsColumnParameter(method, parameter))
        {
            ReportHardCodedColumns(context, argument.Value);
        }
    }

    private static bool IsColumnParameter(IMethodSymbol method, IParameterSymbol parameter)
    {
        var type = method.ContainingType;
        var isColumn = (type.Name, method.Name) switch
        {
            ("ColumnSet", ".ctor" or "AddColumn" or "AddColumns") =>
                parameter.Type.SpecialType == SpecialType.System_String ||
                parameter.Type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String },
            ("FilterExpression", "AddCondition") or
            ("ConditionExpression" or "OrderExpression", ".ctor") or
            ("QueryExpression", "AddOrder") => parameter.Name == "attributeName",
            ("QueryExpression" or "LinkEntity", "AddLink") or
            ("LinkEntity", ".ctor") => parameter.Name is "linkFromAttributeName" or "linkToAttributeName",
            _ => false,
        };

        return isColumn && type.ContainingNamespace.ToDisplayString() == QueryNamespace;
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property: var property })
            return;

        var type = property.ContainingType;
        if ((type.Name, property.Name) is
            ("ConditionExpression" or "OrderExpression", "AttributeName") or
            ("LinkEntity", "LinkFromAttributeName" or "LinkToAttributeName") &&
            type.ContainingNamespace.ToDisplayString() == QueryNamespace)
        {
            ReportHardCodedColumns(context, assignment.Value);
        }
    }

    private static void ReportHardCodedColumns(OperationAnalysisContext context, IOperation value)
    {
        if (value.ConstantValue is { HasValue: true, Value: string column })
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, value.Syntax.GetLocation(), column));
        }
        else if (value is IArrayCreationOperation { Initializer: { } initializer })
        {
            foreach (var element in initializer.ElementValues)
            {
                ReportHardCodedColumns(context, element);
            }
        }
    }
}