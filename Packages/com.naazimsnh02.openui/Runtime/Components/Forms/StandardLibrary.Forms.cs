using OpenUI.Components.Forms;
using OpenUI.UIToolkit;

namespace OpenUI.Components
{
    public static partial class StandardLibrary
    {
        /// <summary>The 19 form components. Item types (SelectItem, CheckBoxItem, ...) are drawn by their parent.</summary>
        static partial void RegisterForms(ComponentRegistry registry)
        {
            registry
                .Register("Form", () => new FormComponent())
                .Register("FormControl", () => new FormControlComponent())
                .Register("Label", () => new LabelComponent())
                .Register("Input", () => new InputComponent())
                .Register("TextArea", () => new TextAreaComponent())
                .Register("Select", () => new SelectComponent())
                .Register("SelectItem", () => new ItemComponent())
                .Register("DatePicker", () => new DatePickerComponent())
                .Register("Slider", () => new SliderComponent())
                .Register("CheckBoxGroup", () => new CheckBoxGroupComponent())
                .Register("CheckBoxItem", () => new ItemComponent())
                .Register("RadioGroup", () => new RadioGroupComponent())
                .Register("RadioItem", () => new ItemComponent())
                .Register("SwitchGroup", () => new SwitchGroupComponent())
                .Register("SwitchItem", () => new ItemComponent())
                .Register("Chips", () => new ChipsComponent())
                .Register("ChipItem", () => new ItemComponent())
                .Register("OptionCards", () => new OptionCardsComponent())
                .Register("OptionCard", () => new ItemComponent());
        }
    }
}
