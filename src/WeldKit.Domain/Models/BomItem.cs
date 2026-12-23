namespace WeldKit.Domain.Models
{
    /// <summary>
    /// BOM 行实体——原 MppExcelAddIn.Bom.BomItem 迁移而来。
    /// <para>
    /// 2026-10-23：原 <c>MaterialItem</c> 已合并进本类（两者字段完全重合，本类是超集）。
    /// 现在**转换链（<c>BomTransformService</c>）、界面表格、本地库 <c>cbom</c>、写 ERP**
    /// 全程只用这一个类型，不再需要中间转换。
    /// </para>
    /// <para>
    /// 同日继承 <see cref="ObservableModel"/>：实现了 <c>INotifyPropertyChanged</c>，
    /// 界面表格里改单元格会**即时反映**，不必再靠"整表 ReplaceItems"刷新。
    /// </para>
    /// </summary>
    public class BomItem : ObservableModel
    {
        private string _partNum;
        private string _parentNum;
        private string _standard = string.Empty;
        private string _name = string.Empty;
        private string _material = string.Empty;
        private string _spec = string.Empty;
        private double _quantity;
        private double _weight;
        private string _remark = string.Empty;
        private string _partNo;
        private string _materialCategory = string.Empty;
        private string _codePrefix = string.Empty;
        private string _erpItemCode = string.Empty;
        private string _errorMsg = string.Empty;
        private string _newCreateCode = string.Empty;

        // BOM 行的基础字段（转换链产出的也是这些）
        public string PartNum { get { return _partNum; } set { Set(ref _partNum, value); } }                     // 件号
        public string ParentNum { get { return _parentNum; } set { Set(ref _parentNum, value); } }               // 父件号
        public string Standard { get { return _standard; } set { Set(ref _standard, value); } }                  // 标准
        public string Name { get { return _name; } set { Set(ref _name, value); } }                              // 名称
        public string Material { get { return _material; } set { Set(ref _material, value); } }                  // 材质
        public string Spec { get { return _spec; } set { Set(ref _spec, value); } }                              // 规格
        public double Quantity { get { return _quantity; } set { Set(ref _quantity, value); } }                  // 数量
        public double Weight { get { return _weight; } set { Set(ref _weight, value); } }                        // 重量
        public string Remark { get { return _remark; } set { Set(ref _remark, value); } }                        // 备注
        public string PartNo { get { return _partNo; } set { Set(ref _partNo, value); } }                        // 件号纯数字

        // 业务扩展字段
        public string MaterialCategory { get { return _materialCategory; } set { Set(ref _materialCategory, value); } }  // 物料类别名称
        public string CodePrefix { get { return _codePrefix; } set { Set(ref _codePrefix, value); } }                // 物料类别前缀代码
        public string ErpItemCode { get { return _erpItemCode; } set { Set(ref _erpItemCode, value); } }            // ERP 物料编号
        public string ErrorMsg { get { return _errorMsg; } set { Set(ref _errorMsg, value); } }                     // 错误信息
        public string NewCreateCode { get { return _newCreateCode; } set { Set(ref _newCreateCode, value); } }      // 是否新建品号
    }
}
