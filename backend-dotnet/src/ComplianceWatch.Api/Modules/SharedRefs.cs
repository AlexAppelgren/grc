using System.ComponentModel;

namespace ComplianceWatch.Modules;

// The references every module puts on its records, defined once so the contract has one
// component of each name. Child namespaces (ComplianceWatch.Modules.<Name>) see them without a using.

[Description("A row of a vocabulary as every picker, pill, filter and export reads it: the key to store and compare, the kind when its list has one, and the label in the reader's language. A tone is never here: a pill's tone follows its slot or the row's own kind.")]
public sealed record VocabRef(
    [property: Description("The row's key. It never changes: store, compare and send back this, never the label.")] string Key,
    [property: Description("The row's fixed kind where its list has one, else null.")] string? Kind,
    [property: Description("The label in the reader's language: their own, then the organisation's default, then English, then the original, then the key itself.")] string Label);

[Description("A record named on another, as every screen and list reads it: the id to store and compare, and a name to show. A person, a unit of the organisation or an agent access entry; the field that carries it says which. A person's id and name are the only personal data a record carries about them.")]
public sealed record NamedRef(
    [property: Description("The record's id.")] Guid Id,
    [property: Description("The name to show.")] string Name);

[Description("One of the research agents, named the way a screen may label it: its definition key, which never changes, and its id.")]
public sealed record AgentRef(
    [property: Description("The agent definition's id.")] Guid Id,
    [property: Description("The agent definition's key, for example watch-sweeper.")] string Key);

[Description("One public page a model's output rests on, so a reader can check a sentence against its source rather than trust it. Stored on the generation row as JSON.")]
public sealed record AiCitation(
    [property: Description("How the cited source reads in a sentence, 1 to 500 characters, in the publisher's own words. Reported by whoever made the model call: check it by opening url.")] string Label,
    [property: Description("The page's address, http or https, at most 2000 characters.")] string Url);
