using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F69: the private wrapper of the three card-rule test files. It reaches JDG.CardRules.CardRuleGame (the fixture the
    /// builder writes in Assets/Tests/CardRules) by type name across the loaded assemblies and calls its members by name,
    /// so that these tests compile and start before the fixture exists, and then fail on "CardRuleGame: type not found".
    /// It never names a game type. It collects one failure line per fault, in the formats of the brief, and the test
    /// reports them all in one assertion.
    /// </summary>
    internal sealed class CardRuleDriver : IDisposable
    {
        public const string TypeName = "JDG.CardRules.CardRuleGame";
        public const string CasesFile = "card-rule-cases.json";
        public const string CasesPath = "Assets/Tests/Acceptance/EditMode/card-rule-cases.json";
        private const BindingFlags AnyPublic = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        private readonly Type _type;
        private readonly object _game;
        private readonly Dictionary<string, MethodInfo> _methods = new Dictionary<string, MethodInfo>();
        private readonly Dictionary<string, PropertyInfo> _properties = new Dictionary<string, PropertyInfo>();
        private readonly List<string> _failures = new List<string>();
        private string _moment = "start";

        private CardRuleDriver(Type type, object game, string problem)
        {
            _type = type;
            _game = game;
            Problem = problem;
        }

        /// <summary>Null when the fixture exists and was built; otherwise the first line every test of the class fails with.</summary>
        public string Problem { get; }

        /// <summary>The faults found so far in the case being played.</summary>
        public IReadOnlyList<string> Failures => _failures;

        /// <summary>Looks the fixture up by type name and builds it once. Never throws: a missing type is a failure of each test.</summary>
        public static CardRuleDriver Open()
        {
            Type type = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = assembly.GetType(TypeName, false);
                }
                catch (Exception)
                {
                    type = null;
                }

                if (type != null) break;
            }

            if (type == null) return new CardRuleDriver(null, null, "CardRuleGame: type not found");

            try
            {
                return new CardRuleDriver(type, Activator.CreateInstance(type), null);
            }
            catch (Exception error)
            {
                var inner = error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
                return new CardRuleDriver(type, null, $"CardRuleGame: {inner.GetType().Name}: {inner.Message}");
            }
        }

        /// <summary>Fails the test now when the fixture is missing.</summary>
        public void Require()
        {
            if (Problem != null) Assert.Fail(Problem);
        }

        /// <summary>Starts a case of card-rule-cases.json: the fixture is checked first, then the file, then the case is dealt.</summary>
        public void BeginCase(string id)
        {
            Require();
            _failures.Clear();
            _moment = "start";
            var fullPath = Path.GetFullPath(CasesPath);
            if (!File.Exists(fullPath)) Assert.Fail($"{CasesFile}: file not found ({fullPath})");
            try
            {
                Call("StartCase", CasesPath, id);
            }
            catch (Exception error)
            {
                Assert.Fail($"{id}: {error.GetType().Name}: {error.Message}");
            }
        }

        /// <summary>Starts a game from two lists of titles, for the tests of the fixture and of the sweep.</summary>
        public void BeginGame(string[] p1, string[] p2)
        {
            Require();
            _failures.Clear();
            _moment = "start";
            Guard("Start", () => Call("Start", p1, p2), null);
        }

        /// <summary>Names the moment the next lines of failure carry.</summary>
        public void At(string moment)
        {
            _moment = moment;
        }

        /// <summary>Adds a failure line prefixed with the current moment.</summary>
        public void Add(string text)
        {
            _failures.Add($"{_moment}: {text}");
        }

        /// <summary>Reports every failure of the case in one assertion, one line each; the lines of Errors come last.</summary>
        public void Finish()
        {
            _moment = "end";
            foreach (var line in Strings("Errors")) Add(line);
            if (_failures.Count > 0) Assert.Fail(string.Join("\n", _failures));
        }

        /// <summary>The ids of one group of the file, in file order, read by the fixture (Newtonsoft is not in this assembly).</summary>
        public string[] CaseIds(string group, List<string> failures)
        {
            var fullPath = Path.GetFullPath(CasesPath);
            if (!File.Exists(fullPath))
            {
                failures.Add($"{CasesFile}: file not found ({fullPath})");
                return null;
            }

            try
            {
                return (string[])Call("CaseIds", CasesPath, group);
            }
            catch (Exception error)
            {
                failures.Add($"{CasesFile}: {group}: {error.GetType().Name}: {error.Message}");
                return null;
            }
        }

        /// <summary>Calls a public member of the fixture by name; a static one when the object is not needed. Throws what the member threw.</summary>
        public object Call(string name, params object[] args)
        {
            if (!_methods.TryGetValue(name, out var method))
            {
                method = _type.GetMethods(AnyPublic).FirstOrDefault(each => each.Name == name);
                _methods[name] = method;
            }

            if (method == null) throw new MissingMethodException($"CardRuleGame has no public method {name}");
            if (!method.IsStatic && _game == null) throw new InvalidOperationException("CardRuleGame was not built");
            try
            {
                return method.Invoke(method.IsStatic ? null : _game, args);
            }
            catch (TargetInvocationException error)
            {
                throw error.InnerException ?? error;
            }
        }

        /// <summary>Reads a public property of the fixture by name.</summary>
        public object Read(string name)
        {
            if (!_properties.TryGetValue(name, out var property))
            {
                property = _type.GetProperty(name, AnyPublic);
                _properties[name] = property;
            }

            if (property == null) throw new MissingMemberException($"CardRuleGame has no public property {name}");
            try
            {
                return property.GetValue(_game);
            }
            catch (TargetInvocationException error)
            {
                throw error.InnerException ?? error;
            }
        }

        /// <summary>Disposes the fixture, which destroys its objects.</summary>
        public void Dispose()
        {
            (_game as IDisposable)?.Dispose();
        }

        // ---- turns -------------------------------------------------------------------------------------------

        /// <summary>The player whose turn it is.</summary>
        public int CurrentPlayer => Guard("CurrentPlayer", () => Convert.ToInt32(Read("CurrentPlayer")), 0);

        /// <summary>The phase name.</summary>
        public string Phase => Guard("Phase", () => (string)Read("Phase"), "");

        /// <summary>The player label of the round display.</summary>
        public string Label => Guard("Label", () => (string)Read("Label"), "");

        /// <summary>One press of the next-phase button.</summary>
        public void NextPhase()
        {
            Guard("NextPhase", () => Call("NextPhase"), null);
        }

        /// <summary>Presses next phase until the turn of the other player has started.</summary>
        public void EndTurn()
        {
            Guard("EndTurn", () => Call("EndTurn"), null);
        }

        /// <summary>Lets the given number of turns pass (each a call of EndTurn).</summary>
        public void PassTurns(int count)
        {
            for (var i = 0; i < count; i++) EndTurn();
        }

        /// <summary>Presses next phase until the attack phase; a line of failure when it is not reached.</summary>
        public void ToAttack()
        {
            for (var i = 0; i < 6 && Phase != "Attack"; i++) NextPhase();
            var phase = Phase;
            if (phase != "Attack") Add($"phase Attack not reached, still {phase}");
        }

        // ---- actions -----------------------------------------------------------------------------------------

        /// <summary>The value "Poser la carte" gets for this card.</summary>
        public bool CanPutDown(string title) => Guard($"CanPutDown {title}", () => (bool)Call("CanPutDown", title), false);

        /// <summary>Puts a card down or plays it; a line of failure when the screen does not offer it.</summary>
        public bool Put(string title)
        {
            var done = Guard($"PutDown {title}", () => (bool)Call("PutDown", title), false);
            if (!done) Add($"{title}: \"Poser la carte\" greyed, expected offered");
            return done;
        }

        /// <summary>Equips an equipment card to an invocation of a player; a line of failure when it is not offered.</summary>
        public bool Equip(string equipment, int player, string invocation)
        {
            var done = Guard($"Equip {equipment}", () => (bool)Call("Equip", equipment, player, invocation), false);
            if (!done) Add($"{equipment}: \"Poser la carte\" greyed, expected offered");
            return done;
        }

        /// <summary>"Attaquer" for this invocation of the current player.</summary>
        public bool CanAttack(string invocation) => Guard($"CanAttack {invocation}", () => (bool)Call("CanAttack", invocation), false);

        /// <summary>The valid targets of this invocation, the player entity written Player.</summary>
        public string[] Targets(string attacker) => Guard($"Targets {attacker}", () => (string[])Call("Targets", attacker), new string[0]);

        /// <summary>Attacks; lines of failure when "Attaquer" is not offered, the target is not offered or the fixture refuses.</summary>
        public bool Attack(string attacker, string target)
        {
            if (!CanAttack(attacker))
            {
                Add($"{attacker}: \"Attaquer\" not offered, expected offered");
                return false;
            }

            var targets = Targets(attacker);
            if (!Has(targets, target))
            {
                Add($"targets [{string.Join(", ", targets)}], expected [{target}]");
                return false;
            }

            var done = Guard($"Attack {attacker}", () => (bool)Call("Attack", attacker, target), false);
            if (!done) Add($"{attacker}: attack on {target} refused");
            return done;
        }

        /// <summary>Attacks only when "Attaquer" and the target are both offered; says nothing otherwise.</summary>
        public void AttackIfOffered(string attacker, string target)
        {
            if (CanAttack(attacker) && Has(Targets(attacker), target)) Attack(attacker, target);
        }

        /// <summary>Uses "Action spéciale" of an invocation of the current player; a line of failure when it is not offered.</summary>
        public bool UseAction(string invocation)
        {
            var done = Guard($"UseAction {invocation}", () => (bool)Call("UseAction", invocation), false);
            if (!done) Add($"{invocation}: \"Action spéciale\" not offered, expected offered");
            return done;
        }

        /// <summary>Queues the answer of the next card window. Call it just before the action that opens the window.</summary>
        public void Choose(params string[] titles)
        {
            Guard("Choose", () => Call("Choose", new object[] { titles }), null);
        }

        /// <summary>Queues the answer of the next question. Call it just before the action that asks it.</summary>
        public void Say(bool yes)
        {
            Guard("Say", () => Call("Say", yes), null);
        }

        // ---- reads -------------------------------------------------------------------------------------------

        /// <summary>One line per dialog shown.</summary>
        public string[] Shown => Strings("Shown");

        /// <summary>The cards of a zone of a player, by zone name as in the lines of failure.</summary>
        public string[] Zone(string zone, int player)
        {
            switch (zone)
            {
                case "pile": return Guard("Pile", () => (string[])Call("Pile", player), new string[0]);
                case "hand": return Guard("Hand", () => (string[])Call("Hand", player), new string[0]);
                case "invocations": return Guard("Invocations", () => (string[])Call("Invocations", player), new string[0]);
                case "yellow bin": return Guard("YellowBin", () => (string[])Call("YellowBin", player), new string[0]);
                case "effect cards": return Guard("EffectCards", () => (string[])Call("EffectCards", player), new string[0]);
                case "field card":
                    var field = Guard("FieldCard", () => (string)Call("FieldCard", player), null);
                    return field == null ? new string[0] : new[] { field };
                default: throw new ArgumentException($"unknown zone {zone}");
            }
        }

        /// <summary>The equipment of an invocation of a player, null when none.</summary>
        public string EquipmentOf(int player, string invocation) => Guard($"EquipmentOf {invocation}", () => (string)Call("EquipmentOf", player, invocation), null);

        /// <summary>The attack the game reads on an invocation.</summary>
        public float AttackOf(int player, string invocation) => Guard($"AttackOf {invocation}", () => Convert.ToSingle(Call("AttackOf", player, invocation)), float.NaN);

        /// <summary>The defence the game reads on an invocation.</summary>
        public float DefenseOf(int player, string invocation) => Guard($"DefenseOf {invocation}", () => Convert.ToSingle(Call("DefenseOf", player, invocation)), float.NaN);

        /// <summary>The families of an invocation, in order.</summary>
        public string[] FamiliesOf(int player, string invocation) => Guard($"FamiliesOf {invocation}", () => (string[])Call("FamiliesOf", player, invocation), new string[0]);

        /// <summary>The life stars of a player.</summary>
        public float Life(int player) => Guard($"Life {player}", () => Convert.ToSingle(Call("Life", player)), float.NaN);

        private string[] Strings(string property) => Guard(property, () => (string[])Read(property), new string[0]);

        // ---- expectations ------------------------------------------------------------------------------------

        /// <summary>The life stars of a player must be this number.</summary>
        public void ExpectLife(int player, float expected)
        {
            var found = Life(player);
            if (!Same(found, expected)) Add($"life of player {player} {Fmt(found)}, expected {Fmt(expected)}");
        }

        /// <summary>The attack and the defence of an invocation must be these numbers.</summary>
        public void ExpectStars(int player, string invocation, float attack, float defence)
        {
            var foundAttack = AttackOf(player, invocation);
            if (!Same(foundAttack, attack)) Add($"{invocation}: attack {Fmt(foundAttack)}, expected {Fmt(attack)}");
            var foundDefence = DefenseOf(player, invocation);
            if (!Same(foundDefence, defence)) Add($"{invocation}: defence {Fmt(foundDefence)}, expected {Fmt(defence)}");
        }

        /// <summary>The defence of an invocation must be this number.</summary>
        public void ExpectDefence(int player, string invocation, float defence)
        {
            var found = DefenseOf(player, invocation);
            if (!Same(found, defence)) Add($"{invocation}: defence {Fmt(found)}, expected {Fmt(defence)}");
        }

        /// <summary>The families of an invocation must be these, in this order.</summary>
        public void ExpectFamilies(int player, string invocation, params string[] expected)
        {
            var found = FamiliesOf(player, invocation);
            if (!found.Select(Norm).SequenceEqual(expected.Select(Norm))) Add($"{invocation}: families [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>The card must be in this zone of this player.</summary>
        public void ExpectIn(string zone, int player, string title)
        {
            if (!Has(Zone(zone, player), title)) Add($"{title}: not in the {zone} of player {player}");
        }

        /// <summary>The card must not be in this zone of this player.</summary>
        public void ExpectOut(string zone, int player, string title)
        {
            if (Has(Zone(zone, player), title)) Add($"{title}: still in the {zone} of player {player}");
        }

        /// <summary>The equipment of an invocation must be this card, or none when null.</summary>
        public void ExpectEquipment(int player, string invocation, string expected)
        {
            var found = EquipmentOf(player, invocation);
            if (!SameTitle(found, expected)) Add($"{invocation}: equipment {found ?? "none"}, expected {expected ?? "none"}");
        }

        /// <summary>"Poser la carte" must be offered, or greyed.</summary>
        public void ExpectOffered(string title, bool offered)
        {
            var found = CanPutDown(title);
            if (found && !offered) Add($"{title}: \"Poser la carte\" offered, expected greyed");
            if (!found && offered) Add($"{title}: \"Poser la carte\" greyed, expected offered");
        }

        /// <summary>"Attaquer" must be offered, or not.</summary>
        public void ExpectAttackOffered(string invocation, bool offered)
        {
            var found = CanAttack(invocation);
            if (found && !offered) Add($"{invocation}: \"Attaquer\" offered, expected not");
            if (!found && offered) Add($"{invocation}: \"Attaquer\" not offered, expected offered");
        }

        /// <summary>The targets of an attacker must be exactly these (or hold these when exact is false), in any order.</summary>
        public void ExpectTargets(string attacker, bool exact, params string[] expected)
        {
            var found = Targets(attacker);
            var foundSet = found.Select(Norm).OrderBy(each => each, StringComparer.Ordinal).ToArray();
            var expectedSet = expected.Select(Norm).OrderBy(each => each, StringComparer.Ordinal).ToArray();
            var good = exact ? foundSet.SequenceEqual(expectedSet) : expectedSet.All(each => foundSet.Contains(each));
            if (!good) Add($"targets [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>The hand of a player must hold this number of cards.</summary>
        public void ExpectHandCount(int player, int count)
        {
            var found = Zone("hand", player).Length;
            if (found != count) Add($"hand of player {player} holds {found}, expected {count}");
        }

        /// <summary>The pile of a player must hold this number of cards.</summary>
        public void ExpectPileCount(int player, int count)
        {
            var found = Zone("pile", player).Length;
            if (found != count) Add($"pile of player {player} holds {found}, expected {count}");
        }

        /// <summary>The hand of a player must hold exactly these cards, in any order.</summary>
        public void ExpectHandIs(int player, params string[] expected)
        {
            var found = Zone("hand", player);
            var foundSet = found.Select(Norm).OrderBy(each => each, StringComparer.Ordinal).ToArray();
            var expectedSet = expected.Select(Norm).OrderBy(each => each, StringComparer.Ordinal).ToArray();
            if (!foundSet.SequenceEqual(expectedSet)) Add($"hand of player {player} [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>The turn must be the turn of this player, in phase Choose.</summary>
        public void ExpectTurnOf(int player)
        {
            var found = CurrentPlayer;
            if (found != player) Add($"turn of player {found}, expected player {player}");
            var phase = Phase;
            if (phase != "Choose") Add($"phase {phase}, expected Choose");
        }

        /// <summary>The label of the round display must be this text.</summary>
        public void ExpectLabel(string expected)
        {
            var found = Label;
            if (found != expected) Add($"label \"{found}\", expected \"{expected}\"");
        }

        /// <summary>A window shown must list exactly these cards, in any order.</summary>
        public void ExpectWindow(string title, params string[] expected)
        {
            var windows = Shown.Where(line => line.StartsWith("window \"", StringComparison.Ordinal)).ToArray();
            if (windows.Length == 0)
            {
                Add($"no window \"{title}\"");
                return;
            }

            if (windows.Any(line => ListIs(line, expected))) return;
            Add($"window lists [{ListOf(windows[windows.Length - 1])}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>A window shown with the order to give must list all these cards.</summary>
        public void ExpectOrderWindow(string title, params string[] expected)
        {
            var windows = Shown.Where(line => line.StartsWith("window \"", StringComparison.Ordinal)).ToArray();
            var ordered = windows.Where(line => line.EndsWith(" (order)", StringComparison.Ordinal)).ToArray();
            if (ordered.Length == 0)
            {
                Add($"no window \"{title}\"");
                return;
            }

            if (ordered.Any(line => expected.All(card => Norm(ListOf(line)).Contains(Norm(card))))) return;
            Add($"window lists [{ListOf(ordered[ordered.Length - 1])}], expected [{string.Join(", ", expected)}]");
        }

        // ---- helpers -----------------------------------------------------------------------------------------

        /// <summary>Whether the list holds the title, compared ordinally after NFC.</summary>
        public static bool Has(IEnumerable<string> titles, string title) => titles.Any(each => SameTitle(each, title));

        /// <summary>Titles are compared ordinally after Normalize(FormC).</summary>
        public static bool SameTitle(string a, string b) => a == null || b == null ? a == b : Norm(a) == Norm(b);

        /// <summary>The text of a title in NFC.</summary>
        public static string Norm(string text) => text == null ? null : text.Normalize(NormalizationForm.FormC);

        /// <summary>A number in the invariant culture.</summary>
        public static string Fmt(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static bool Same(float a, float b) => Math.Abs(a - b) < 0.001f;

        /// <summary>The part of a window line between the brackets.</summary>
        private static string ListOf(string line)
        {
            var open = line.IndexOf("\": [", StringComparison.Ordinal);
            var close = line.LastIndexOf(']');
            return open < 0 || close < open + 4 ? line : line.Substring(open + 4, close - open - 4);
        }

        private static bool ListIs(string line, string[] expected)
        {
            var rest = Norm(ListOf(line));
            foreach (var title in expected)
            {
                var at = rest.IndexOf(Norm(title), StringComparison.Ordinal);
                if (at < 0) return false;
                rest = rest.Remove(at, Norm(title).Length);
            }

            return rest.Replace(",", string.Empty).Trim().Length == 0;
        }

        private T Guard<T>(string label, Func<T> action, T fallback)
        {
            try
            {
                return action();
            }
            catch (Exception error)
            {
                _failures.Add($"{_moment}: {label}: {error.GetType().Name}: {error.Message}");
                return fallback;
            }
        }
    }
}
