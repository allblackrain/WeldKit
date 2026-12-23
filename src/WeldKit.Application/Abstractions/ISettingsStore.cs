using System;
using System.Collections.Generic;

namespace WeldKit.Application.Abstractions
{
    /// <summary>
    /// 配置存储端口（连接串、路径等）。实现：Infrastructure/Settings。
    /// </summary>
    public interface ISettingsStore
    {
        /// <summary>读取配置项，不存在时返回 null。</summary>
        string Get(string key);

        /// <summary>读取配置项，不存在时返回默认值。</summary>
        string Get(string key, string defaultValue);

        /// <summary>写入/更新配置项（内存），调用 <see cref="Save"/> 持久化。</summary>
        void Set(string key, string value);

        /// <summary>持久化所有配置项。</summary>
        void Save();

        /// <summary>启动时从存储加载。</summary>
        void Load();
    }
}
