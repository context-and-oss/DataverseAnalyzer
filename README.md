# Dataverse Analyzer

A Roslyn analyzer enforcing coding standards for Dataverse/.NET projects.

## Rules Overview

| ID | Rule | Category | Severity |
|----|------|----------|----------|
| CT0001 | Braceless control flow must be return/throw/continue/break/yield break | Style | Error |
| CT0002 | Enum properties should not be assigned literal values | Usage | Warning |
| CT0003 | Remove empty parentheses from object initialization | Style | Error |
| CT0004 | Remove braces from single control flow statements | Style | Error |
| CT0005 | Constructor has duplicate DI parameter types | Usage | Warning |
| CT0006 | Plugin class missing XML documentation | Documentation | Warning |
| CT0007 | Use ContainsAttributes instead of Contains on Entity | Usage | Warning |
| CT0008 | AddFilteredAttributes not allowed on Create | Usage | Error |
| CT0009 | PreImage not allowed on Create | Usage | Error |
| CT0010 | PostImage not allowed on Delete | Usage | Error |
| CT0014 | Use GetColumnName for QueryExpression columns | Usage | Warning |

## Style Rules

### CT0001: Braceless Control Flow

Control flow statements without braces can only contain: `return`, `throw`, `continue`, `break`, or `yield break`.

```csharp
// Allowed
if (condition)
    return;

// Not allowed - triggers CT0001
if (condition)
    DoSomething();
```

### CT0003: Object Initialization Parentheses

Remove empty parentheses when using object initializers.

```csharp
// Allowed
var account = new Account { Name = "Test" };

// Not allowed - triggers CT0003
var account = new Account() { Name = "Test" };
```

### CT0004: Braced Control Flow

Remove braces when a block contains only a single control flow statement.

```csharp
// Allowed
if (condition)
    return;

// Not allowed - triggers CT0004
if (condition)
{
    return;
}
```

## Usage Rules

### CT0002: Enum Assignment

Enum properties should use enum values, not literals.

```csharp
// Allowed
AccountCategoryCode = AccountCategoryCode.Standard;

// Not allowed - triggers CT0002
AccountCategoryCode = 1;
```

### CT0005: Duplicate DI Parameters

Constructors shouldn't have multiple parameters of the same DI type (Service, Repository, Handler, Provider, Factory, Manager, Client).

```csharp
// Not allowed - triggers CT0005
public MyClass(IUserService userService, IUserService adminService) { }
```

### CT0007: Entity Contains

Use type-safe `ContainsAttributes` instead of string-based `Contains` on Entity types.

```csharp
// Allowed
if (account.ContainsAttributes(x => x.Name))

// Not allowed - triggers CT0007
if (account.Contains("name"))
```

### CT0008-CT0010: Plugin Step Configuration

These rules prevent invalid plugin step configurations in Dataverse:

| Rule | Restriction | Reason |
|------|-------------|--------|
| CT0008 | No `AddFilteredAttributes` on Create | Filtered attributes have no effect on Create |
| CT0009 | No PreImage on Create | No previous record state exists |
| CT0010 | No PostImage on Delete | No record state exists after deletion |

```csharp
// Not allowed - triggers CT0008
RegisterPluginStep<Account>(EventOperation.Create)
    .AddFilteredAttributes(a => a.Name);

// Not allowed - triggers CT0009
RegisterPluginStep<Account>(EventOperation.Create)
    .AddImage(ImageType.PreImage);

// Not allowed - triggers CT0010
RegisterPluginStep<Account>(EventOperation.Delete)
    .AddImage(ImageType.PostImage);
```

### CT0014: QueryExpression Column Names

Use the non-generic `GetColumnName` method generated on each early-bound entity by the XrmContext `rewrite` branch. Pass a property selector instead of hard-coding the Dataverse attribute name. The rule checks compile-time strings in `ColumnSet` constructors and add methods, filter conditions, sort expressions, and link attributes. Entity names, aliases, and condition values are not checked.

```csharp
// Allowed (Account is an XrmContext-generated entity)
var query = new QueryExpression(Account.EntityLogicalName)
{
    ColumnSet = new ColumnSet(Account.GetColumnName(account => account.Name)),
};
query.Criteria.AddCondition(Account.GetColumnName(account => account.Name), ConditionOperator.Equal, "Acme");

// Not allowed - triggers CT0014 on each "name"
query.ColumnSet = new ColumnSet("name");
query.Criteria.AddCondition("name", ConditionOperator.Equal, "Acme");
```

## Documentation Rules

### CT0006: Plugin Documentation

Classes implementing `IPlugin` must have XML documentation.

```csharp
// Allowed
/// <summary>Updates account name on create.</summary>
public class UpdateAccountPlugin : IPlugin { }

// Not allowed - triggers CT0006
public class UpdateAccountPlugin : IPlugin { }
```

## Usage

### Building

Use the .NET 10 SDK to build and run tests. The analyzer assembly still targets .NET Standard 2.0 for Roslyn host compatibility.

```bash
dotnet build src\DataverseAnalyzer\DataverseAnalyzer.csproj --configuration Release
```

### Integration

Reference the analyzer in your project:

```xml
<ItemGroup>
  <Analyzer Include="path\to\DataverseAnalyzer.dll" />
</ItemGroup>
```

## Publishing to NuGet.org

The deploy workflow uses NuGet.org Trusted Publishing. It exchanges a GitHub Actions OIDC token for a short-lived NuGet API key instead of using a stored API key.

Before publishing:

1. In GitHub, create a `release` Actions environment and add a `NUGET_USER` secret there. Set it to the NuGet.org profile username of the person who creates the Trusted Publishing policy (not their email address or the organization name).
2. In NuGet.org, create a Trusted Publishing policy under the owner of `DataverseAnalyzer`. Enter this repository's owner and name, `deploy.yml` as the workflow file, and `release` as the environment. Scope the policy to `DataverseAnalyzer` and allow publishing new versions (or publishing a new package if it does not exist yet).
3. Push a version tag (for example, `v1.2.3`) or publish a GitHub release for one. After the first successful OIDC publish, revoke the old API key and remove the `NUGET_API_KEY` GitHub secret if nothing else uses it.
