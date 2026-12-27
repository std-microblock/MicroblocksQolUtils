using System.Reflection;
using System.Runtime.CompilerServices;
using Celeste;
using Celeste.Mod.MicroblocksQolUtils;
using Celeste.Mod.UI;

int assertions = 0;
void Check(bool condition, string message) {
    assertions++;
    if (!condition) throw new Exception(message);
}

const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
Type optionsType = typeof(MaterialModOptions);
var tryGetOption = optionsType.GetMethod("TryGetOption", PrivateStatic)!;

(string Kind, string[] Labels) Snapshot(TextMenu.Item item) {
    object?[] arguments = [item, null];
    Check((bool)tryGetOption.Invoke(null, arguments)!, $"no option snapshot: {item.GetType().Name}");
    object snapshot = arguments[1]!;
    Type snapshotType = snapshot.GetType();
    string kind = snapshotType.GetProperty("Kind")!.GetValue(snapshot)!.ToString()!;
    var options = (List<string>)snapshotType.GetProperty("Options")!.GetValue(snapshot)!;
    return (kind, options.ToArray());
}

Check(Snapshot(new TextMenu.Option<bool>("toggle").Add("Off", false, true).Add("On", true)).Kind
    == "Switch", "bool option with standard labels should be a switch");
Check(Snapshot(new TextMenu.Option<bool>("fold-counter").Add("Fancy", true, true).Add("Subtle", false)).Kind
    == "Dropdown", "bool option with custom labels should be a dropdown");
Check(Snapshot(new TextMenu.Option<string>("mode").Add("Off", "off", true).Add("On", "on")).Kind
    == "Dropdown", "string option should be a dropdown");
Check(Snapshot(new TextMenu.Option<TestBinary>("binary").Add("Off", TestBinary.Off, true).Add("On", TestBinary.On)).Kind
    == "Dropdown", "two-value enum option should be a dropdown");
Check(Snapshot(new TextMenu.Option<int>("int-range")
        .Add("0", 0, true).Add("1", 1).Add("2", 2)).Kind
    == "Range", "consecutive numeric int option should be a range");
Check(Snapshot(new TextMenu.Option<int>("int-sparse")
        .Add("0", 0, true).Add("5", 5).Add("10", 10)).Kind
    == "Dropdown", "sparse int option should be a dropdown");
Check(Snapshot(new TextMenu.Option<int>("int-named")
        .Add("Low", 0, true).Add("Mid", 1).Add("High", 2)).Kind
    == "Dropdown", "named int option should be a dropdown");
Check(Snapshot(new TextMenu.Slider("slider", value => value.ToString(), 0, 2)).Kind
    == "Range", "numeric slider should be a range");
Check(Snapshot(new TextMenu.Slider("named-slider",
        value => new[] { "Low", "Mid", "High" }[value], 0, 2)).Kind
    == "Dropdown", "named slider should be a dropdown");

// The cached classification must follow a change handler that is attached
// after the item has already been shown (Everest exposes Change() on the item).
var enumProperty = typeof(TestModeHolder).GetProperty(nameof(TestModeHolder.Value))!;
var intProperty = typeof(TestIntHolder).GetProperty(nameof(TestIntHolder.Value))!;

var lateEnum = new TextMenu.Slider("late-enum", value => value.ToString(), 0, 2);
Check(Snapshot(lateEnum).Kind == "Range", "numeric slider should start as a range");
lateEnum.OnValueChange = new Action<int>(new PropertyHolder { Property = enumProperty }.Apply);
Check(Snapshot(lateEnum).Kind == "Dropdown", "cached kind did not follow a late enum change handler");

var lateInt = new TextMenu.Slider("late-int", value => value.ToString(), 0, 2);
lateInt.OnValueChange = new Action<int>(new PropertyHolder { Property = intProperty }.Apply);
Check(Snapshot(lateInt).Kind == "Range", "int-backed slider should stay a range");

// Values can also be mutated in place; labels and kind must follow on the next read.
var mutable = new TextMenu.Slider("mutable", value => value.ToString(), 0, 2);
Check(Snapshot(mutable).Kind == "Range", "mutable slider should start as a range");
mutable.Values[0] = Tuple.Create("Low", 0);
Check(Snapshot(mutable).Labels[0] == "Low", "cached labels did not follow a replaced value");
Check(Snapshot(mutable).Kind == "Dropdown", "cached kind did not follow a replaced value");

mutable.Values.Clear();
mutable.Values.Add(Tuple.Create("Off", 0));
mutable.Values.Add(Tuple.Create("On", 1));
(string Kind, string[] Labels) refreshed = Snapshot(mutable);
Check(refreshed.Kind == "Dropdown", "cached kind did not follow a resized value list");
Check(string.Join(',', refreshed.Labels) == "Off,On", "cached labels did not follow a resized value list");

var extractStringExit = optionsType.GetMethod("ExtractStringExitCallback", PrivateStatic)!;
Type optionStringType = typeof(OuiModOptionString);
var onExitField = optionStringType.GetField("OnExit",
    BindingFlags.Instance | BindingFlags.NonPublic)!;
MethodInfo initDefault = optionStringType.GetMethods(
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    .First(method => method.Name == "Init" && method.IsGenericMethodDefinition
        && method.GetParameters().Length == 4)
    .MakeGenericMethod(typeof(OuiModOptions));
MethodInfo initWithExit = optionStringType.GetMethods(
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    .First(method => method.Name == "Init" && method.IsGenericMethodDefinition
        && method.GetParameters().Length == 5)
    .MakeGenericMethod(typeof(OuiModOptions));

object defaultOption = RuntimeHelpers.GetUninitializedObject(optionStringType);
initDefault.Invoke(defaultOption, ["x", (Action<string>)(_ => { }), 10, 1]);
Action<bool>? defaultExit = (Action<bool>?)onExitField.GetValue(defaultOption);
Check((Action<bool>?)extractStringExit.Invoke(null, [defaultExit]) is null,
    "default Init<T> navigation callback should not be treated as a user OnExit");

object userOption = RuntimeHelpers.GetUninitializedObject(optionStringType);
Action<bool> userExit = _ => { };
initWithExit.Invoke(userOption, ["x", (Action<string>)(_ => { }), userExit, 10, 1]);
Action<bool>? wrappedExit = (Action<bool>?)onExitField.GetValue(userOption);
Check(ReferenceEquals(extractStringExit.Invoke(null, [wrappedExit]), userExit),
    "user OnExit callback should be unwrapped from the navigation wrapper");

var descriptionCandidates = optionsType.GetMethod("DescriptionCandidates", PrivateStatic)!;

TextMenuExt.SubHeaderExt NewDescription(string title) =>
    new TextMenuExt.EaseInSubHeaderExt(title, true, null!, "info");

TextMenu.Item firstOption = new TextMenu.Option<int>("one");
TextMenuExt.SubHeaderExt firstDescription = NewDescription("first");
TextMenuExt.SubHeaderExt secondDescription = NewDescription("second");
TextMenu.Item secondOption = new TextMenu.Option<int>("two");
TextMenuExt.SubHeaderExt thirdDescription = NewDescription("third");
List<TextMenu.Item> descriptionItems = [
    firstOption, firstDescription, secondDescription, secondOption, thirdDescription
];

IReadOnlyList<TextMenuExt.SubHeaderExt> CandidatesOf(TextMenu.Item owner) =>
    (IReadOnlyList<TextMenuExt.SubHeaderExt>)descriptionCandidates.Invoke(
        null, [descriptionItems, owner])!;

IReadOnlyList<TextMenuExt.SubHeaderExt> firstCandidates = CandidatesOf(firstOption);
Check(firstCandidates.Count == 2 && ReferenceEquals(firstCandidates[0], firstDescription)
    && ReferenceEquals(firstCandidates[1], secondDescription),
    "descriptions after an owner should be returned in order");
IReadOnlyList<TextMenuExt.SubHeaderExt> secondCandidates = CandidatesOf(secondOption);
Check(secondCandidates.Count == 1 && ReferenceEquals(secondCandidates[0], thirdDescription),
    "only descriptions immediately after the owner should be attached");
IReadOnlyList<TextMenuExt.SubHeaderExt> descriptionOwnCandidates = CandidatesOf(firstDescription);
Check(descriptionOwnCandidates.Count == 1
    && ReferenceEquals(descriptionOwnCandidates[0], secondDescription),
    "a description item should see the descriptions that follow it");

descriptionItems.Remove(firstOption);
IReadOnlyList<TextMenuExt.SubHeaderExt> rebuiltCandidates = CandidatesOf(secondOption);
Check(rebuiltCandidates.Count == 1 && ReferenceEquals(rebuiltCandidates[0], thirdDescription),
    "description lookup should rebuild after the list changes");

FieldInfo dialogLanguageField = typeof(Dialog).GetField("Language",
    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
FieldInfo dialogFallbackField = typeof(Dialog).GetField("FallbackLanguage",
    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
object? originalLanguage = dialogLanguageField.GetValue(null);
object? originalFallback = dialogFallbackField.GetValue(null);
Language stubLanguage = (Language)RuntimeHelpers.GetUninitializedObject(typeof(Language));
stubLanguage.Dialog = new Dictionary<string, string>();
stubLanguage.Cleaned = new Dictionary<string, string> {
    ["MODOPTIONS_NEEDSRELAUNCH"] = "relaunch"
};
dialogLanguageField.SetValue(null, stubLanguage);
dialogFallbackField.SetValue(null, stubLanguage);

var selectDescription = optionsType.GetMethod("SelectDescription", PrivateStatic)!;
var refreshOwnerWarningState = optionsType.GetMethod("RefreshOwnerWarningState", PrivateStatic)!;
string selectedSkin = "a";
TextMenuExt.EaseInSubHeaderExt NewSkinDescription(string title) =>
    new(title, false, null!, "info");
TextMenuExt.EaseInSubHeaderExt skinDescriptionA = NewSkinDescription("descA");
TextMenuExt.EaseInSubHeaderExt skinDescriptionB = NewSkinDescription("descB");
var skinOption = new TextMenu.Option<string>("variant");
skinOption.Add("A", "a", true).Add("B", "b");
List<(string, TextMenuExt.EaseInSubHeaderExt)> skinDescriptions = [
    ("a", skinDescriptionA), ("b", skinDescriptionB)
];
skinOption.OnEnter += () => {
    foreach ((string skin, TextMenuExt.EaseInSubHeaderExt description) in skinDescriptions)
        description.FadeVisible = selectedSkin == skin;
};
skinOption.OnLeave += () => {
    foreach ((string _, TextMenuExt.EaseInSubHeaderExt description) in skinDescriptions)
        description.FadeVisible = false;
};
skinOption.OnValueChange += skinId => {
    selectedSkin = skinId;
    foreach ((string skin, TextMenuExt.EaseInSubHeaderExt description) in skinDescriptions)
        description.FadeVisible = selectedSkin == skin;
};
List<TextMenu.Item> skinItems = [skinOption, skinDescriptionA, skinDescriptionB];
TextMenu.Item? SelectedSkinDescription() =>
    (TextMenu.Item?)selectDescription.Invoke(null, [skinItems, skinOption]);
void RefreshSkinOwner(bool ownerSelected) =>
    refreshOwnerWarningState.Invoke(null,
        [skinOption, (IReadOnlyList<TextMenu.Item>)skinItems, ownerSelected]);

Check(SelectedSkinDescription() is null,
    "selection-toggled descriptions should not show before the initial probe");
RefreshSkinOwner(false);
RefreshSkinOwner(false);
Check(SelectedSkinDescription() is TextMenuExt.SubHeaderExt shown
    && ReferenceEquals(shown, skinDescriptionA),
    "the selected value description should stay visible without selection");
skinOption.OnLeave!.Invoke();
Check(SelectedSkinDescription() is TextMenuExt.SubHeaderExt persisted
    && ReferenceEquals(persisted, skinDescriptionA),
    "the description should stay visible after OnLeave hides it");
selectedSkin = "b";
skinOption.OnValueChange!.Invoke("b");
skinOption.OnEnter!.Invoke();
RefreshSkinOwner(true);
Check(SelectedSkinDescription() is TextMenuExt.SubHeaderExt switched
    && ReferenceEquals(switched, skinDescriptionB),
    "changing the option value should switch the persistent description");
skinOption.OnLeave!.Invoke();
RefreshSkinOwner(false);
Check(SelectedSkinDescription() is TextMenuExt.SubHeaderExt switchedBack
    && ReferenceEquals(switchedBack, skinDescriptionB),
    "the new value description should remain visible after leaving the row");

dialogLanguageField.SetValue(null, originalLanguage);
dialogFallbackField.SetValue(null, originalFallback);

Console.WriteLine($"ModOptions integration tests passed ({assertions} assertions)");

enum TestMode {
    Off,
    On,
    Auto
}

enum TestBinary {
    Off,
    On
}

static class TestModeHolder {
    public static TestMode Value { get; set; }
}

static class TestIntHolder {
    public static int Value { get; set; }
}

sealed class PropertyHolder {
    public PropertyInfo? Property;
    public void Apply(int value) { }
}
