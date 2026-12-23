namespace WeldKit.Domain.Models
{
    /// <summary>接管过程卡四类卡标识（本地库 nozzle_card_row.card 列取值，界面 Tab 顺序一致）。</summary>
    public static class NozzleCardKinds
    {
        public const string FlangeAuto = "FlangeAuto";
        public const string FlangeManual = "FlangeManual";
        public const string Shell = "Shell";
        public const string Channel = "Channel";

        /// <summary>按界面 Tab 顺序（0=自动焊,1=手工焊,2=筒体,3=管箱）。</summary>
        public static readonly string[] All = { FlangeAuto, FlangeManual, Shell, Channel };
    }
}
