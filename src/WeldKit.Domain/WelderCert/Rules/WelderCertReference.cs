using System.Collections.Generic;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Domain.WelderCert.Rules
{
    /// <summary>
    /// 代号生成 / 牌号反查所需的 TSG Z6002—2026 参考数据（表A-1~A-5 + 牌号表）。
    ///
    /// 原项目中这些数据由 <c>DatabaseService.GetXxx()</c> 直连 SQLite 读取（Services 层直接访问数据层）。
    /// WeldKit 为四层架构，Domain 不得做 IO，故改为端口注入：由基础设施层实现本接口，
    /// 组合根启动时通过 <see cref="WelderCertReference.Configure"/> 注入。
    /// </summary>
    public interface IWelderCertReferenceData
    {
        /// <summary>焊接方法代号（表A-1）：Code → Name。</summary>
        List<KeyValuePair<string, string>> GetWeldMethods();

        /// <summary>金属材料类别（表A-2）：Code → Name。</summary>
        List<KeyValuePair<string, string>> GetMaterialCategories();

        /// <summary>试件位置代号（表A-4）：Code → Name（板/管同名代号均保留）。</summary>
        List<KeyValuePair<string, string>> GetTestPiecePositions();

        /// <summary>填充金属类别（表A-3）：Code → Name。</summary>
        List<KeyValuePair<string, string>> GetFillerMetalCategories();

        /// <summary>焊接工艺因素代号（表A-5）：Code → Name。</summary>
        List<KeyValuePair<string, string>> GetWeldingProcessFactors();

        /// <summary>焊接工艺因素代号 → 自动化级别（手工焊/机动焊/自动焊/摩擦焊）。</summary>
        List<KeyValuePair<string, string>> GetWeldingProcessFactorLevels();

        /// <summary>母材牌号表全部行（MaterialGrades）。</summary>
        List<MaterialGradeRow> GetAllMaterialGrades();

        /// <summary>填充金属牌号表全部行（FillerMetalGrades）。</summary>
        List<FillerGradeRow> GetAllFillerMetalGrades();
    }

    /// <summary>
    /// 参考数据的当前来源（由组合根注入）。
    ///
    /// 与原项目的差异（部署适配）：原版各查找表是 <c>Lazy&lt;&gt;</c> 静态缓存，直连数据库；
    /// 这里集中到本类缓存，并在 <see cref="Configure"/> 时清空重建 ——
    /// 既保持“查表零开销”，又避免「先访问、后配置」导致缓存为空的历史隐患。
    /// </summary>
    public static class WelderCertReference
    {
        private static IWelderCertReferenceData _source;
        private static Dictionary<string, string> _weldMethods;
        private static Dictionary<string, string> _materialCategories;
        private static Dictionary<string, string> _testPiecePositions;
        private static Dictionary<string, string> _fillerMetalCategories;
        private static Dictionary<string, string> _processFactors;
        private static Dictionary<string, string> _processFactorLevels;

        /// <summary>注入参考数据源并重建各查找表缓存。</summary>
        public static void Configure(IWelderCertReferenceData source)
        {
            _source = source;
            _weldMethods = null;
            _materialCategories = null;
            _testPiecePositions = null;
            _fillerMetalCategories = null;
            _processFactors = null;
            _processFactorLevels = null;
        }

        /// <summary>当前数据源（未注入时为 null）。</summary>
        public static IWelderCertReferenceData Source { get { return _source; } }

        /// <summary>焊接方法代号（表A-1）。</summary>
        public static Dictionary<string, string> WeldMethods
        {
            get
            {
                if (_weldMethods == null) _weldMethods = ToDict(_source == null ? null : _source.GetWeldMethods());
                return _weldMethods;
            }
        }

        /// <summary>金属材料类别（表A-2）。</summary>
        public static Dictionary<string, string> MaterialCategories
        {
            get
            {
                if (_materialCategories == null) _materialCategories = ToDict(_source == null ? null : _source.GetMaterialCategories());
                return _materialCategories;
            }
        }

        /// <summary>试件位置代号（表A-4）；同名代号（板/管）保留首个，仅用于预览描述。</summary>
        public static Dictionary<string, string> TestPiecePositions
        {
            get
            {
                if (_testPiecePositions == null)
                {
                    var d = new Dictionary<string, string>();
                    var list = _source == null ? null : _source.GetTestPiecePositions();
                    if (list != null)
                    {
                        foreach (var kv in list)
                            if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;   // 同名代号保留首个
                    }
                    _testPiecePositions = d;
                }
                return _testPiecePositions;
            }
        }

        /// <summary>填充金属类别（表A-3）。</summary>
        public static Dictionary<string, string> FillerMetalCategories
        {
            get
            {
                if (_fillerMetalCategories == null) _fillerMetalCategories = ToDict(_source == null ? null : _source.GetFillerMetalCategories());
                return _fillerMetalCategories;
            }
        }

        /// <summary>焊接工艺因素代号（表A-5）。</summary>
        public static Dictionary<string, string> WeldingProcessFactors
        {
            get
            {
                if (_processFactors == null) _processFactors = ToDict(_source == null ? null : _source.GetWeldingProcessFactors());
                return _processFactors;
            }
        }

        /// <summary>焊接工艺因素代号 → 自动化级别。</summary>
        public static Dictionary<string, string> WeldingProcessFactorLevels
        {
            get
            {
                if (_processFactorLevels == null) _processFactorLevels = ToDict(_source == null ? null : _source.GetWeldingProcessFactorLevels());
                return _processFactorLevels;
            }
        }

        private static Dictionary<string, string> ToDict(List<KeyValuePair<string, string>> list)
        {
            var d = new Dictionary<string, string>();
            if (list == null) return d;
            foreach (var kv in list) d[kv.Key] = kv.Value;
            return d;
        }
    }
}
