using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WeldKit.Domain.Models
{
    /// <summary>
    /// 可通知属性变化的模型基类（2026-10-23）。
    /// <para>
    /// 背景：WPF 的 DataGrid 绑定 <c>ObservableCollection&lt;T&gt;</c> 时，只有元素实现
    /// <see cref="INotifyPropertyChanged"/>，**单元格里的值改了才会即时反映到界面**。
    /// 原先 <c>BomItem</c> 没实现它，BOM 界面只能靠"整表 ReplaceItems 重新绑定"来刷新；
    /// 改用强类型 + INPC 后就不用再整体刷新了。
    /// </para>
    /// </summary>
    public abstract class ObservableModel : INotifyPropertyChanged
    {
        /// <summary>属性变化通知（界面绑定用）。</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>触发属性变化通知。</summary>
        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        /// <summary>赋值并在值确实变化时触发通知（返回是否发生变化）。</summary>
        protected bool Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
