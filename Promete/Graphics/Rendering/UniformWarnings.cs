using System;
using System.Collections.Generic;
using Promete.Internal;

namespace Promete.Graphics.Rendering;

/// <summary>
/// シェーダーに反映されなかった <see cref="Material"/> の Uniform を、1 度だけ警告するヘルパーです。
/// </summary>
internal sealed class UniformWarnings
{
    private readonly HashSet<(int Shader, string Name, Type? Type)> _warned = [];

    /// <summary>シェーダーに同名の Uniform がないことを警告します。</summary>
    /// <param name="shader">シェーダーのハンドル。</param>
    /// <param name="name">Uniform の名前。</param>
    public void WarnNotFound(int shader, string name)
    {
        if (_warned.Add((shader, name, null)))
            LogHelper.Warn(
                $"Material に設定した \"{name}\" は無視されました。シェーダーに同名の uniform がないか、使われていません。"
            );
    }

    /// <summary>Uniform の値の型に対応していないことを警告します。</summary>
    /// <param name="shader">シェーダーのハンドル。</param>
    /// <param name="name">Uniform の名前。</param>
    /// <param name="value">設定された値。</param>
    public void WarnUnsupportedType(int shader, string name, object? value)
    {
        var type = value?.GetType();
        if (_warned.Add((shader, name, type ?? typeof(void))))
            LogHelper.Warn(
                $"Material に設定した \"{name}\" は無視されました。{type?.FullName ?? "null"} 型の値には対応していません。"
            );
    }

    /// <summary>指定したシェーダーの警告の記録を削除します。</summary>
    /// <param name="shader">シェーダーのハンドル。</param>
    public void Forget(int shader) => _warned.RemoveWhere(x => x.Shader == shader);
}
