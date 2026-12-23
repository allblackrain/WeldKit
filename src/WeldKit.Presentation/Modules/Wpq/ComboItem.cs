namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// ComboBox 选项辅助类 —— 逐行移植自原参考实现.Forms.ComboItem：
    /// 承载“显示文字 + 主键 Id”，用于焊接方法等需要携带 Id 的下拉框。
    /// （原版 MakeAutoComplete 依赖 WinForms AutoCompleteSource，WPF 下改用
    ///  ComboBox.IsEditable/IsTextSearchEnabled，故未保留该方法。）
    /// </summary>
    public sealed class ComboItem
    {
        public string Text { get; set; }
        public int Id { get; set; }

        public ComboItem(string text, int id)
        {
            Text = text;
            Id = id;
        }

        public override string ToString()
        {
            return Text;
        }
    }
}
