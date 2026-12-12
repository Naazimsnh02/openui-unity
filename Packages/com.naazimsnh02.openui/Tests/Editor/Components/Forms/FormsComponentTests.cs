using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenUI.Components;
using OpenUI.Components.Forms;
using OpenUI.Lang;
using UnityEditor;
using UnityEngine.UIElements;
using static OpenUI.UIToolkit.Tests.Forms.F;

namespace OpenUI.UIToolkit.Tests.Forms
{
    public class FormsComponentTests
    {
        private OpenUIView _view;
        private EditorWindow _window;
        private readonly List<ActionEvent> _events = new List<ActionEvent>();

        [SetUp]
        public void SetUp()
        {
            ErrorBoundary.LogExceptions = false;
            _view = View();
            _events.Clear();
            _view.ActionTriggered += e => _events.Add(e);
            Attach(); // change events (typing) need a panel
        }

        [TearDown]
        public void TearDown()
        {
            ErrorBoundary.LogExceptions = true;
            if (_window != null) _window.Close();
            _window = null;
        }

        private void Render(ElementNode root, bool streaming = false, bool force = false)
        {
            _view.RenderTree(root, streaming, force);
            _view.Flush();
        }

        private void Attach() => _window ??= F.Attach(_view);

        /// <summary>Clicks a real Button, then renders the state change (errors show on the next pass).</summary>
        private void Click(string id)
        {
            Find<ButtonComponent>(_view, id).Click();
            _view.Flush();
        }

        private void AssertNoErrors() => Assert.That(_view.Errors, Is.Empty, string.Join("\n", _view.Errors.Select(e => e.Message)));

        // ---- Registration ---------------------------------------------------------------------

        [Test]
        public void RegistersAllNineteenFormComponents()
        {
            var names = new[]
            {
                "Form", "FormControl", "Label", "Input", "TextArea", "Select", "SelectItem", "DatePicker", "Slider",
                "CheckBoxGroup", "CheckBoxItem", "RadioGroup", "RadioItem", "SwitchGroup", "SwitchItem", "Chips",
                "ChipItem", "OptionCards", "OptionCard",
            };
            var registry = StandardLibrary.CreateRegistry();
            foreach (var n in names) Assert.That(registry.Contains(n), n);
        }

        [Test]
        public void EveryComponentMountsWithNoProps()
        {
            var types = new[]
            {
                "Form", "FormControl", "Label", "Input", "TextArea", "Select", "SelectItem", "DatePicker", "Slider",
                "CheckBoxGroup", "CheckBoxItem", "RadioGroup", "RadioItem", "SwitchGroup", "SwitchItem", "Chips",
                "ChipItem", "OptionCards", "OptionCard",
            };
            var children = types.Select((t, i) => (object)S("n" + i, t)).ToArray();
            Render(Stack("root", children), true);
            AssertNoErrors();
            Render(Stack("root", children), false, true);
            AssertNoErrors();
            Assert.That(_view.Tree.MountCount, Is.EqualTo(types.Length + 1));
        }

        // ---- Input ----------------------------------------------------------------------------

        [Test]
        public void InputInFormWritesFormStateWithComponentType()
        {
            Render(Stack("root", Form("f", "contact", List(Control("c", "Email", S("email", "Input", ("name", "email"), ("placeholder", "you@x.com")))), Submit())));
            var input = Find<InputComponent>(_view, "email");
            input.TextField.value = "a@b.co";
            _view.Flush();

            var entry = FormEntry(_view, "contact", "email");
            Assert.That(entry["value"], Is.EqualTo("a@b.co"));
            Assert.That(entry["componentType"], Is.EqualTo("input"));

            Click("submit");
            Assert.That(_events, Has.Count.EqualTo(1));
            Assert.That(_events[0].FormName, Is.EqualTo("contact"));
            var contact = (OuiObject)_events[0].FormState["contact"];
            Assert.That(((OuiObject)contact["email"])["value"], Is.EqualTo("a@b.co"), "formState is { formName: fields }");
        }

        [Test]
        public void InputOutsideFormWritesPageLevelState()
        {
            Render(Stack("root", S("note", "Input", ("name", "note"))));
            Find<InputComponent>(_view, "note").TextField.value = "rush";
            Assert.That(FieldValue(_view, null, "note"), Is.EqualTo("rush"));
        }

        [Test]
        public void BoundInputReadsAndWritesTheVariable()
        {
            Session0().Store.Set("$q", "start");
            Render(Stack("root", S("q", "Input", ("name", "search"), ("value", new StateBinding("$q")))));
            var input = Find<InputComponent>(_view, "q");
            Assert.That(input.TextField.value, Is.EqualTo("start"));
            input.TextField.value = "late";
            Assert.That(Session0().Store.Get("$q"), Is.EqualTo("late"));
            Assert.That(FieldValue(_view, null, "search"), Is.Null, "a bound field does not write form state");

            Session0().Store.Set("$q", "from host");
            _view.Flush();
            Assert.That(input.TextField.value, Is.EqualTo("from host"));
        }

        private OpenUISession Session0()
        {
            if (_view.ViewSession == null) _view.RenderTree(null, false);
            return _view.Session;
        }

        [Test]
        public void InputUpdatesInPlaceAndAppliesTypes()
        {
            Render(Stack("root", S("p", "Input", ("name", "pw"), ("placeholder", "Pass"))), true);
            var input = Find<InputComponent>(_view, "p");
            var field = input.TextField;
            Render(Stack("root", S("p", "Input", ("name", "pw"), ("placeholder", "Password"), ("type", "password"))), false);
            Assert.That(Find<InputComponent>(_view, "p"), Is.SameAs(input));
            Assert.That(input.TextField, Is.SameAs(field));
            Assert.That(field.isPasswordField, Is.True);
            Assert.That(field.textEdition.placeholder, Is.EqualTo("Password"));
        }

        [Test]
        public void TypingIsIgnoredWhileStreamingAndControlsAreDisabled()
        {
            Render(Stack("root", S("i", "Input", ("name", "x"))), true);
            var input = Find<InputComponent>(_view, "i");
            Assert.That(input.Root.enabledSelf, Is.False);
            input.TextField.value = "nope";
            Assert.That(FieldValue(_view, null, "x"), Is.Null);
            Render(Stack("root", S("i", "Input", ("name", "x"))), false, true);
            Assert.That(input.Root.enabledSelf, Is.True);
        }

        [Test]
        public void TextFieldKeepsFocusCaretAndValueAcrossReconciles()
        {
            Attach();
            ElementNode Tree(int i) => Stack("root",
                S("t", "Label", ("text", "Title " + new string('.', i))),
                Form("f", "signup", List(Control("c", "Name", S("name", "Input", ("name", "name"), ("rules", Obj(("required", true)))))), Submit()));
            Render(Tree(0), false);
            var input = Find<InputComponent>(_view, "name");
            var field = input.TextField;
            field.value = "hello world";
            _view.Flush();
            field.Focus();
            field.SelectRange(5, 5);
            var focused = _view.panel.focusController.focusedElement;
            Assert.That(focused, Is.Not.Null);

            for (int i = 1; i < 15; i++) Render(Tree(i), false);

            Assert.That(Find<InputComponent>(_view, "name"), Is.SameAs(input));
            Assert.That(input.TextField, Is.SameAs(field));
            Assert.That(field.value, Is.EqualTo("hello world"));
            Assert.That(field.cursorIndex, Is.EqualTo(5));
            Assert.That(_view.panel.focusController.focusedElement, Is.SameAs(focused));
        }

        [Test]
        public void TextAreaIsMultilineAndSizedByRows()
        {
            Render(Stack("root", S("ta", "TextArea", ("name", "notes"), ("rows", 5d))));
            var ta = Find<TextAreaComponent>(_view, "ta");
            Assert.That(ta.TextField.multiline, Is.True);
            Assert.That(ta.TextField.style.minHeight.value.value, Is.EqualTo(5 * TextAreaComponent.RowHeight + 16f));
            ta.TextField.value = "line 1\nline 2";
            Assert.That(FieldValue(_view, null, "notes"), Is.EqualTo("line 1\nline 2"));
        }

        // ---- Validation and submit ------------------------------------------------------------

        private ElementNode SignupForm(string emailHint = null) => Stack("root", Form("f", "signup",
            List(
                Control("cName", "Name", S("name", "Input", ("name", "name"), ("rules", Obj(("required", true), ("minLength", 2d))))),
                Control("cEmail", "Email", S("email", "Input", ("name", "email"), ("type", "email"), ("rules", Obj(("required", true), ("email", true)))), emailHint),
                Control("cNote", "Note", S("note", "Input", ("name", "note")))),
            Submit("submit", "Create"), Submit("cancel", "Cancel", "secondary")));

        [Test]
        public void SubmitIsBlockedUntilEveryFieldPassesAndErrorsShowInline()
        {
            Render(SignupForm("We never share it"));
            var emailControl = Find<FormControlComponent>(_view, "cEmail").Element;
            Assert.That(emailControl.MessageText, Is.EqualTo("We never share it"));
            Assert.That(Find<FormControlComponent>(_view, "cName").Element.Q<Label>(className: "oui-form-control__required").style.display.value,
                Is.EqualTo(DisplayStyle.Flex));

            Click("submit");
            Assert.That(_events, Is.Empty, "invalid form must not submit");
            Assert.That(Find<FormControlComponent>(_view, "cName").Element.Error, Is.EqualTo("This field is required"));
            Assert.That(emailControl.Error, Is.EqualTo("This field is required"));
            Assert.That(emailControl.MessageText, Is.EqualTo("This field is required"));
            Assert.That(Find<FormControlComponent>(_view, "cNote").Element.Error, Is.Null);

            Click("cancel");
            Assert.That(_events, Has.Count.EqualTo(1), "secondary buttons do not validate");
            _events.Clear();

            Find<InputComponent>(_view, "name").TextField.value = "J";
            Find<InputComponent>(_view, "email").TextField.value = "nope";
            Assert.That(emailControl.Error, Is.Null, "typing clears the error");
            _view.Flush();
            Click("submit");
            Assert.That(_events, Is.Empty);
            Assert.That(Find<FormControlComponent>(_view, "cName").Element.Error, Is.EqualTo("Must be at least 2 characters"));
            Assert.That(emailControl.Error, Is.EqualTo("Please enter a valid email"), "first failing rule wins");

            Find<InputComponent>(_view, "name").TextField.value = "Jo";
            Find<InputComponent>(_view, "email").TextField.value = "jo@x.io";
            _view.Flush();
            Click("submit");
            Assert.That(_events, Has.Count.EqualTo(1));
            Assert.That(_events[0].FormName, Is.EqualTo("signup"));
            Assert.That(emailControl.Error, Is.Null);
            Assert.That(emailControl.MessageText, Is.EqualTo("We never share it"));
        }

        [Test]
        public void ErrorsSurviveReRendersAndStandaloneFieldsShowTheirOwnError()
        {
            Render(Stack("root", Form("f", "x", List(S("solo", "Input", ("name", "solo"), ("rules", Obj(("required", true))))), Submit())));
            Click("submit");
            var solo = Find<InputComponent>(_view, "solo");
            var field = (FieldElement)solo.Root;
            Assert.That(field.Error, Is.EqualTo("This field is required"));
            Assert.That(field.Q<Label>(className: "oui-field__error-text").text, Is.EqualTo("This field is required"));
            Assert.That(field.ClassListContains(FieldElement.InvalidUssClassName));

            Render(Stack("root", Form("f", "x", List(S("solo", "Input", ("name", "solo"), ("placeholder", "now"), ("rules", Obj(("required", true))))), Submit())));
            Assert.That(field.Error, Is.EqualTo("This field is required"));
        }

        [Test]
        public void ValidateBeforeActionFollowsUpstreamButtonRules()
        {
            Render(Stack("root", Form("f", "x", List(S("i", "Input", ("name", "i"), ("rules", Obj(("required", true))))),
                Submit(), Submit("odd", "Odd", "nope"))));
            var session = _view.Session;
            var set = new ActionPlan { Steps = new List<ActionStep> { new ActionStep { Type = ActionStepTypes.Set, Target = "$a" } } };
            Assert.That(session.ValidateBeforeAction("x", set, "primary"), Is.True, "@Set only: no validation");
            Assert.That(session.ValidateBeforeAction("x", null, "primary"), Is.False, "no action: validate");
            Assert.That(session.ValidateBeforeAction("x", null, "tertiary"), Is.True);
            Assert.That(session.ValidateBeforeAction(null, null, "primary"), Is.True, "outside a form");
            var mutation = new ActionPlan { Steps = new List<ActionStep> { new ActionStep { Type = ActionStepTypes.Run, RefType = RuntimeRefType.Mutation } } };
            Assert.That(session.ValidateBeforeAction("x", mutation, null), Is.False, "no variant is primary");

            // react-ui validates only for the literal "primary": an unknown variant draws as primary but sends.
            Click("odd");
            Assert.That(_events, Has.Count.EqualTo(1));
            Assert.That(Find<ButtonComponent>(_view, "odd").Button.ClassListContains("oui-btn--primary"));
            Click("submit");
            Assert.That(_events, Has.Count.EqualTo(1), "primary validates and is blocked");
        }

        // ---- Select ---------------------------------------------------------------------------

        private static OuiList SelectItems() => List(
            I("SelectItem", ("value", "de"), ("label", "Germany")),
            I("SelectItem", ("value", "fr"), ("label", "France")),
            I("SelectItem", ("label", "no value")));

        [Test]
        public void SelectShowsPlaceholderThenChosenLabel()
        {
            Render(Stack("root", Form("f", "ship", List(Control("c", "Country", S("sel", "Select", ("name", "country"), ("items", SelectItems()), ("placeholder", "Select a country"), ("rules", Obj(("required", true)))))), Submit())));
            var sel = Find<SelectComponent>(_view, "sel");
            Assert.That(sel.Options.Select(o => o.value), Is.EqualTo(new[] { "de", "fr" }));
            Assert.That(sel.DisplayText, Is.EqualTo("Select a country"));

            Click("submit");
            Assert.That(Find<FormControlComponent>(_view, "c").Element.Error, Is.EqualTo("This field is required"));

            sel.Choose("fr");
            _view.Flush();
            Assert.That(sel.DisplayText, Is.EqualTo("France"));
            Assert.That(FormEntry(_view, "ship", "country")["value"], Is.EqualTo("fr"));
            Assert.That(Find<FormControlComponent>(_view, "c").Element.Error, Is.Null, "a valid pick clears the error");
        }

        [Test]
        public void SelectBoundValueAndSizesAndPopup()
        {
            Attach();
            Session0().Store.Set("$country", "de");
            Render(Stack("root", S("sel", "Select", ("name", "country"), ("items", SelectItems()), ("value", new StateBinding("$country")), ("size", "large"))));
            var sel = Find<SelectComponent>(_view, "sel");
            Assert.That(sel.DisplayText, Is.EqualTo("Germany"));
            Assert.That(sel.Trigger.ClassListContains("oui-select__trigger--large"));

            sel.Open();
            Assert.That(sel.IsOpen, Is.True);
            var layer = _window.rootVisualElement.panel.visualTree.Q(className: PopupLayer.LayerUssClassName);
            Assert.That(layer, Is.Not.Null);
            Assert.That(layer.Query(className: "oui-select__option").ToList(), Has.Count.EqualTo(2));
            sel.Choose("fr");
            Assert.That(sel.IsOpen, Is.False);
            Assert.That(Session0().Store.Get("$country"), Is.EqualTo("fr"));
        }

        // ---- DatePicker -----------------------------------------------------------------------

        [Test]
        public void DatePickerSingleStoresIsoDate()
        {
            Render(Stack("root", Form("f", "appt", List(Control("c", "Day", S("dp", "DatePicker", ("name", "day"), ("rules", Obj(("required", true)))))), Submit())));
            var dp = Find<DatePickerComponent>(_view, "dp");
            Assert.That(dp.DisplayText, Is.EqualTo("Pick a date"));
            Click("submit");
            Assert.That(_events, Is.Empty);
            dp.PickDate(new DateTime(2025, 2, 11));
            _view.Flush();
            Assert.That(FormEntry(_view, "appt", "day")["value"], Is.EqualTo("2025-02-11"));
            Assert.That(dp.DisplayText, Is.EqualTo("Feb 11, 2025"));
            Click("submit");
            Assert.That(_events, Has.Count.EqualTo(1));
        }

        [Test]
        public void DatePickerRangeAndBinding()
        {
            Session0().Store.Set("$appt", "2025-02-11");
            Render(Stack("root",
                S("single", "DatePicker", ("name", "visit"), ("mode", "single"), ("value", new StateBinding("$appt"))),
                S("range", "DatePicker", ("name", "away"), ("mode", "range"))));
            Assert.That(Find<DatePickerComponent>(_view, "single").DisplayText, Is.EqualTo("Feb 11, 2025"));
            var range = Find<DatePickerComponent>(_view, "range");
            Assert.That(range.DisplayText, Is.EqualTo("Pick a date range"));
            range.PickRange(new DateTime(2025, 3, 9), new DateTime(2025, 3, 2));
            _view.Flush();
            var stored = (OuiObject)FieldValue(_view, null, "away");
            Assert.That(stored["from"], Is.EqualTo("2025-03-02"));
            Assert.That(stored["to"], Is.EqualTo("2025-03-09"));
            Assert.That(range.DisplayText, Is.EqualTo("Mar 2 – Mar 9, 2025"));
        }

        [Test]
        public void CalendarPopupPicksSingleAndRange()
        {
            var single = new CalendarPopup(false, new DateTime(2025, 2, 11), null, new DateTime(2025, 2, 1));
            Assert.That(single.Title, Is.EqualTo("February 2025"));
            DateTime? picked = null;
            bool done = false;
            single.Picked += (s, e, c) => { picked = s; done = c; };
            single.Pick(new DateTime(2025, 2, 20));
            Assert.That(picked, Is.EqualTo(new DateTime(2025, 2, 20)));
            Assert.That(done, Is.True);
            single.ShowMonth(1);
            Assert.That(single.Title, Is.EqualTo("March 2025"));

            var range = new CalendarPopup(true, null, null);
            var completes = new List<bool>();
            range.Picked += (s, e, c) => completes.Add(c);
            range.Pick(new DateTime(2025, 5, 10));
            range.Pick(new DateTime(2025, 5, 4));
            Assert.That(completes, Is.EqualTo(new[] { false, true }));
            Assert.That(range.Start, Is.EqualTo(new DateTime(2025, 5, 4)));
            Assert.That(range.End, Is.EqualTo(new DateTime(2025, 5, 10)));
            Assert.That(range.Query<Label>(className: "oui-calendar__day--in-range").ToList(), Has.Count.EqualTo(5));
            Assert.That(CalendarPopup.ParseDate("2025-02-11T10:00:00.000Z"), Is.EqualTo(new DateTime(2025, 2, 11)));
        }

        [Test]
        public void CalendarClampsExtremeDates()
        {
            Assert.That(CalendarPopup.ParseDate("0001-01-01"), Is.EqualTo(CalendarPopup.MinDate));
            Assert.That(CalendarPopup.ParseDate("9999-12-31"), Is.EqualTo(CalendarPopup.MaxDate));
            var low = new CalendarPopup(false, new DateTime(1, 1, 1), null, new DateTime(1, 1, 1));
            Assert.DoesNotThrow(() => low.ShowMonth(-1));
            Assert.DoesNotThrow(() => low.Pick(DateTime.MinValue));
            var high = new CalendarPopup(true, new DateTime(9999, 12, 31), DateTime.MaxValue, DateTime.MaxValue);
            Assert.DoesNotThrow(() => high.ShowMonth(1));
            Assert.DoesNotThrow(() => high.ShowMonth(int.MaxValue));
            Assert.That(high.Month, Is.LessThanOrEqualTo(CalendarPopup.MaxDate));
            Render(Stack("root", S("dp", "DatePicker", ("name", "d"), ("value", "0001-01-01"))));
            AssertNoErrors();
        }

        [Test]
        public void SelectClosesWhenItemsShrinkWhileOpen()
        {
            Attach();
            ElementNode Tree(OuiList items) => Stack("root", S("sel", "Select", ("name", "country"), ("items", items)));
            Render(Tree(SelectItems()));
            var sel = Find<SelectComponent>(_view, "sel");
            sel.Open();
            Assert.That(sel.IsOpen, Is.True);
            Assert.DoesNotThrow(() => Render(Tree(List(I("SelectItem", ("value", "de"), ("label", "Germany")))), false, true));
            Assert.That(sel.IsOpen, Is.False, "rows built for the old items are dropped");
            AssertNoErrors();
        }

        [Test]
        public void FieldWithoutANameWritesNothing()
        {
            Render(Stack("root", Form("f", "x", List(S("i", "Input", ("placeholder", "no name yet"))), Submit())));
            Find<InputComponent>(_view, "i").TextField.value = "typed";
            Assert.That(_view.Session.Store.Get("x"), Is.Null, "no field stored under an empty name");
        }

        [Test]
        public void DatePickerOpensCalendarInPanel()
        {
            Attach();
            Render(Stack("root", S("dp", "DatePicker", ("name", "d"))));
            var dp = Find<DatePickerComponent>(_view, "dp");
            dp.Open();
            Assert.That(dp.IsOpen, Is.True);
            Assert.That(dp.Calendar, Is.Not.Null);
            dp.Calendar.Pick(new DateTime(2025, 1, 15));
            Assert.That(dp.IsOpen, Is.False);
            Assert.That(FieldValue(_view, null, "d"), Is.EqualTo("2025-01-15"));
        }

        // ---- Slider ---------------------------------------------------------------------------

        [Test]
        public void SliderShowsDefaultAndWritesOnCommitOnly()
        {
            ElementNode Tree() => Stack("root", Form("f", "filters", List(
                S("ram", "Slider", ("name", "ram"), ("variant", "discrete"), ("min", 8d), ("max", 64d), ("step", 8d), ("defaultValue", List(16d)), ("label", "RAM")),
                S("price", "Slider", ("name", "price"), ("variant", "continuous"), ("min", 0d), ("max", 3000d), ("step", 50d), ("defaultValue", List(250d, 900d)))), Submit()));
            Render(Tree(), true);
            var ram = Find<SliderComponent>(_view, "ram");
            Assert.That(ram.ValueText, Is.EqualTo("16"));
            Assert.That(FieldValue(_view, "filters", "ram"), Is.Null, "no hydration while streaming");

            Render(Tree(), false, true);
            Assert.That(FieldValue(_view, "filters", "ram"), Is.Null, "react-ui shows value ?? defaultValue and stores nothing");
            Assert.That(ram.ValueText, Is.EqualTo("16"));

            ram.Slider.SetValue(0, 50, commit: false);
            Assert.That(FieldValue(_view, "filters", "ram"), Is.Null, "dragging does not write state");
            Assert.That(ram.ValueText, Is.EqualTo("48"), "but redraws the value");

            ram.Slider.SetValue(0, 37);
            Assert.That((OuiList)FieldValue(_view, "filters", "ram"), Is.EqualTo(new object[] { 40d }), "snaps to the step");

            var price = Find<SliderComponent>(_view, "price");
            Assert.That(price.Slider.Values.Count, Is.EqualTo(2));
            Assert.That(price.ValueText, Is.EqualTo("250 – 900"));
            price.Slider.SetValue(0, 2000);
            Assert.That((OuiList)FieldValue(_view, "filters", "price"), Is.EqualTo(new object[] { 900d, 900d }), "thumbs never cross");
        }

        [Test]
        public void SliderBoundToVariable()
        {
            Session0().Store.Set("$price", List(250d, 900d));
            Render(Stack("root", S("s", "Slider", ("name", "price"), ("variant", "continuous"), ("min", 0d), ("max", 3000d), ("value", new StateBinding("$price")))));
            var s = Find<SliderComponent>(_view, "s");
            Assert.That(s.ValueText, Is.EqualTo("250 – 900"));
            s.Slider.SetValue(1, 1200);
            Assert.That((OuiList)Session0().Store.Get("$price"), Is.EqualTo(new object[] { 250d, 1200d }));
        }

        // ---- Checkbox, radio, switch ----------------------------------------------------------

        [Test]
        public void CheckBoxGroupAggregatesDefaultsAndValidatesRequired()
        {
            Render(Stack("root", Form("f", "legal", List(Control("c", "Legal", S("cb", "CheckBoxGroup", ("name", "legal"), ("rules", Obj(("required", true))),
                ("items", List(
                    I("CheckBoxItem", ("label", "Terms"), ("description", "v3"), ("name", "tos")),
                    I("CheckBoxItem", ("label", "Privacy"), ("description", ""), ("name", "privacy"))))))), Submit())));
            var cb = Find<CheckBoxGroupComponent>(_view, "cb");
            Assert.That(cb.Rows, Has.Count.EqualTo(2));
            Click("submit");
            Assert.That(_events, Is.Empty);
            Assert.That(Find<FormControlComponent>(_view, "c").Element.Error, Is.EqualTo("This field is required"),
                "react-ui validates the stored value, and nothing is stored before a toggle");

            cb.Rows[0].Click();
            _view.Flush();
            var value = (OuiObject)FieldValue(_view, "legal", "legal");
            Assert.That(value["tos"], Is.EqualTo(true));
            Assert.That(value["privacy"], Is.EqualTo(false));
            Assert.That(cb.Rows[0].Checked, Is.True);
            Click("submit");
            Assert.That(_events, Has.Count.EqualTo(1));
        }

        [Test]
        public void CheckBoxGroupBindingAndDefaultChecked()
        {
            Session0().Store.Set("$notify", Obj(("email", true), ("sms", false)));
            Render(Stack("root",
                S("bound", "CheckBoxGroup", ("name", "notify"), ("value", new StateBinding("$notify")),
                    ("items", List(I("CheckBoxItem", ("label", "Email"), ("name", "email")), I("CheckBoxItem", ("label", "SMS"), ("name", "sms"))))),
                S("defaults", "CheckBoxGroup", ("name", "modules"),
                    ("items", List(I("CheckBoxItem", ("label", "Roadmaps"), ("name", "roadmaps"), ("defaultChecked", true)), I("CheckBoxItem", ("label", "Docs"), ("name", "docs")))))));
            var bound = Find<CheckBoxGroupComponent>(_view, "bound");
            Assert.That(bound.Rows.Select(r => r.Checked), Is.EqualTo(new[] { true, false }));
            bound.Rows[1].Click();
            Assert.That(((OuiObject)Session0().Store.Get("$notify"))["sms"], Is.EqualTo(true));

            var defaults = Find<CheckBoxGroupComponent>(_view, "defaults");
            Assert.That(defaults.Rows.Select(r => r.Checked), Is.EqualTo(new[] { true, false }));
            Assert.That(FieldValue(_view, null, "modules"), Is.Null, "react-ui shows defaultChecked but stores it only after a toggle");
            defaults.Rows[1].Click();
            var stored = (OuiObject)FieldValue(_view, null, "modules");
            Assert.That(stored["roadmaps"], Is.EqualTo(true));
            Assert.That(stored["docs"], Is.EqualTo(true));
        }

        [Test]
        public void RadioGroupDefaultAndSelection()
        {
            Render(Stack("root", S("r", "RadioGroup", ("name", "term"), ("defaultValue", "annual"), ("items", List(
                I("RadioItem", ("label", "Monthly"), ("description", "$24"), ("value", "monthly")),
                I("RadioItem", ("label", "Annual"), ("description", "$240"), ("value", "annual")))))));
            var r = Find<RadioGroupComponent>(_view, "r");
            Assert.That(r.Rows.Select(x => x.Checked), Is.EqualTo(new[] { false, true }));
            Assert.That(FieldValue(_view, null, "term"), Is.Null, "the default is displayed, not stored (react-ui)");
            r.Rows[0].Click();
            _view.Flush();
            Assert.That(FieldValue(_view, null, "term"), Is.EqualTo("monthly"));
            Assert.That(r.Rows.Select(x => x.Checked), Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void SwitchGroupVariantsAndToggle()
        {
            Render(Stack("root", S("sw", "SwitchGroup", ("name", "privacy"), ("variant", "card"), ("items", List(
                I("SwitchItem", ("label", "Analytics"), ("name", "analytics"), ("defaultChecked", true)),
                I("SwitchItem", ("description", "Silence everything"), ("name", "silent")))))));
            var sw = Find<SwitchGroupComponent>(_view, "sw");
            Assert.That(sw.Root.Q(className: "oui-switch-group--card"), Is.Not.Null);
            Assert.That(sw.Rows[1].LabelText, Is.EqualTo(""));
            sw.Rows[1].Click();
            _view.Flush();
            var v = (OuiObject)FieldValue(_view, null, "privacy");
            Assert.That(v["analytics"], Is.EqualTo(true));
            Assert.That(v["silent"], Is.EqualTo(true));
        }

        [Test]
        public void ChoiceRowsAreReusedAsItemsStreamIn()
        {
            var a = I("RadioItem", ("label", "A"), ("value", "a"));
            var b = I("RadioItem", ("label", "B"), ("value", "b"));
            Render(Stack("root", S("r", "RadioGroup", ("name", "x"), ("items", List(a)))), true);
            var r = Find<RadioGroupComponent>(_view, "r");
            var first = r.Rows[0];
            Render(Stack("root", S("r", "RadioGroup", ("name", "x"), ("items", List(a, b)))), true);
            Assert.That(r.Rows, Has.Count.EqualTo(2));
            Assert.That(r.Rows[0], Is.SameAs(first));
            Assert.That(r.Rows[1].LabelText, Is.EqualTo("B"));
        }

        // ---- Chips and OptionCards ------------------------------------------------------------

        [Test]
        public void ChipsMultipleDefaultsToggleAndDisabled()
        {
            Render(Stack("root", S("ch", "Chips", ("name", "topics"), ("type", "multiple"), ("defaultValue", List("tech")), ("items", List(
                I("ChipItem", ("value", "tech"), ("label", "Technology"), ("icon", I("Icon", ("name", "cpu")))),
                I("ChipItem", ("value", "climate"), ("label", "Climate")),
                I("ChipItem", ("value", "halal"), ("label", "Halal"), ("disabled", true)))))));
            AssertNoErrors();
            var ch = Find<ChipsComponent>(_view, "ch");
            Assert.That(ch.Items.Select(i => i.Selected), Is.EqualTo(new[] { true, false, false }));
            Assert.That(ch.Items[0].Media.childCount, Is.EqualTo(1), "icon rendered into the chip");
            Assert.That((OuiList)FieldValue(_view, null, "topics"), Is.EqualTo(new object[] { "tech" }));

            ch.Items[1].Activate();
            ch.Items[2].Activate();
            ch.Items[0].Activate();
            _view.Flush();
            Assert.That((OuiList)FieldValue(_view, null, "topics"), Is.EqualTo(new object[] { "climate" }));
            Assert.That(ch.Items.Select(i => i.Selected), Is.EqualTo(new[] { false, true, false }));
        }

        [Test]
        public void ChipsSingleDeselectClearsWithoutRestoringDefault()
        {
            Render(Stack("root", Form("f", "prefs", List(S("ch", "Chips", ("name", "region"), ("type", "single"), ("defaultValue", "eu"), ("rules", Obj(("required", true))), ("items", List(
                I("ChipItem", ("value", "eu"), ("label", "Europe")), I("ChipItem", ("value", "na"), ("label", "North America")))))))));
            var ch = Find<ChipsComponent>(_view, "ch");
            Assert.That(FormEntry(_view, "prefs", "region")["value"], Is.EqualTo("eu"), "Chips persist their default (react-ui)");
            Assert.That(FormEntry(_view, "prefs", "region")["componentType"], Is.EqualTo("chips"));
            ch.Items[0].Activate();
            _view.Flush();
            Assert.That(FieldValue(_view, "prefs", "region"), Is.EqualTo(""));
            Assert.That(ch.Items.Select(i => i.Selected), Is.EqualTo(new[] { false, false }));
            Assert.That(((FieldElement)ch.Root).Error, Is.EqualTo("This field is required"));
            Assert.That(_view.Session.GetFormValidator("prefs").GetFieldError("region"), Is.EqualTo("This field is required"), "the error lives in the session");
            ch.Items[1].Activate();
            Assert.That(FieldValue(_view, "prefs", "region"), Is.EqualTo("na"));
            Assert.That(((FieldElement)ch.Root).Error, Is.Null);
        }

        [Test]
        public void OptionCardsSingleSelectionAndLayout()
        {
            Render(Stack("root", Form("f", "signup", List(Control("c", "Plan", S("oc", "OptionCards", ("name", "plan"), ("defaultValue", "free"), ("items", List(
                I("OptionCard", ("value", "free"), ("title", "Free"), ("subtitle", "$0/mo"), ("topContent", I("Icon", ("name", "sprout")))),
                I("OptionCard", ("value", "pro"), ("title", "Pro"), ("subtitle", "$12/mo")),
                I("OptionCard", ("value", "team"), ("title", "Team"), ("disabled", true))))))), Submit())));
            AssertNoErrors();
            var oc = Find<OptionCardsComponent>(_view, "oc");
            Assert.That(oc.Items.Select(i => i.TitleText), Is.EqualTo(new[] { "Free", "Pro", "Team" }));
            Assert.That(oc.Items[0].Media.ClassListContains("oui-option-card__media--icon"));
            Assert.That(oc.Columns, Is.EqualTo(3));
            Assert.That(oc.Items.Select(i => i.Selected), Is.EqualTo(new[] { true, false, false }));
            Assert.That(FormEntry(_view, "signup", "plan")["value"], Is.EqualTo("free"));

            oc.Items[1].Activate();
            oc.Items[2].Activate();
            _view.Flush();
            Assert.That(FormEntry(_view, "signup", "plan")["value"], Is.EqualTo("pro"));
            Assert.That(FormEntry(_view, "signup", "plan")["componentType"], Is.EqualTo("optioncards"));
            Assert.That(oc.Items.Select(i => i.Selected), Is.EqualTo(new[] { false, true, false }));
        }

        [Test]
        public void UserValuesSurviveProgramReRenders()
        {
            ElementNode Tree(string def) => Stack("root", S("oc", "OptionCards", ("name", "plan"), ("defaultValue", def), ("items", List(
                I("OptionCard", ("value", "free"), ("title", "Free")), I("OptionCard", ("value", "pro"), ("title", "Pro"))))));
            Render(Tree("free"));
            Find<OptionCardsComponent>(_view, "oc").Items[1].Activate();
            Render(Tree("free"), false, true);
            Render(Tree("pro"), false);
            Render(Tree("free"), false);
            Assert.That(FieldValue(_view, null, "plan"), Is.EqualTo("pro"));
        }

        [Test]
        public void LabelShowsTextWithoutRichText()
        {
            Render(Stack("root", S("l", "Label", ("text", "<b>Shipping</b>"))));
            var label = (Label)Find<LabelComponent>(_view, "l").Root;
            Assert.That(label.text, Is.EqualTo("<b>Shipping</b>"));
            Assert.That(label.enableRichText, Is.False);
        }

        [Test]
        public void FormsLookRightInBothThemes()
        {
            Attach();
            Render(SignupForm());
            Assert.That(OpenUITheme.AddStyleSheet(new VisualElement(), "OpenUI/forms"), Is.True, "forms.uss is in Resources");
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                _view.ThemeMode = mode;
                Click("submit");
                var text = Find<FormControlComponent>(_view, "cName").Element.Q<Label>(className: "oui-form-control__message-text");
                _window.rootVisualElement.MarkDirtyRepaint();
                AssertNoErrors();
                Assert.That(text.text, Is.EqualTo("This field is required"));
            }
        }
    }
}
