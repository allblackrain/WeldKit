namespace WeldKit.Application.Settings
{
    /// <summary>
    /// 设置键常量集中处。界面只读这些常量，读写走
    /// <see cref="WeldKit.Application.Abstractions.ISettingsStore"/> 端口，
    /// 实际存储由 Infrastructure 的 FileSettingsStore 负责（%APPDATA%\WeldKit\settings.ini）。
    /// </summary>
    public static class AppSettingKeys
    {
        /// <summary>节点图图库根目录（JointDiagram）。</summary>
        public const string NodePictureDir = "Welding.NodePictureDir";

        /// <summary>节点图图库默认目录名（相对 %APPDATA%\WeldKit）。</summary>
        public const string NodePictureDirDefault = "JointDiagram";
    }
}
