namespace WeldKit.Application.Abstractions
{
    /// <summary>用户交互端口（替代业务层直接 MessageBox.Show）。实现：Presentation/Services。</summary>
    public interface IUserInteraction
    {
        void Inform(string title, string message);

        void Warn(string title, string message);

        void Error(string title, string message);

        bool Confirm(string title, string message);
    }
}
