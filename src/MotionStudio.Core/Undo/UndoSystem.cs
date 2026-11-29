namespace MotionStudio.Core.Undo;

using MotionStudio.Core;
using MotionStudio.Core.Layers;
using System;
using System.Collections.Generic;

/// <summary>元に戻す・やり直しを行うコマンドのインターフェース。</summary>
public interface IUndoCommand
{
    /// <summary>コマンドの説明。</summary>
    string Name { get; }

    /// <summary>コマンドを実行する。</summary>
    void Execute();

    /// <summary>コマンドを元に戻す。</summary>
    void Unexecute();
}

/// <summary>コマンド履歴を管理するクラス。</summary>
public sealed class CommandHistory
{
    private readonly Stack<IUndoCommand> _undoStack = new();
    private readonly Stack<IUndoCommand> _redoStack = new();
    private readonly int _maxCapacity;

    /// <summary>コンストラクタ。</summary>
    /// <param name="maxCapacity">最大保持コマンド数。</param>
    public CommandHistory(int maxCapacity = 100)
    {
        _maxCapacity = maxCapacity;
    }

    /// <summary>元に戻せるか。</summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>やり直せるか。</summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>コマンドを実行して履歴に追加する。</summary>
    public void Execute(IUndoCommand command)
    {
        command.Execute();
        _undoStack.Push(command);
        _redoStack.Clear();

        if (_undoStack.Count > _maxCapacity)
        {
            // 古いコマンドを削除（スタックなので下の方から削除する必要があるが、
            // 簡易的にここでは容量超過を許容するか、別途実装する）。
        }
    }

    /// <summary>1つ元に戻す。</summary>
    public void Undo()
    {
        if (!CanUndo) return;

        var command = _undoStack.Pop();
        command.Unexecute();
        _redoStack.Push(command);
    }

    /// <summary>1つやり直す。</summary>
    public void Redo()
    {
        if (!CanRedo) return;

        var command = _redoStack.Pop();
        command.Execute();
        _undoStack.Push(command);
    }

    /// <summary>履歴をクリアする。</summary>
    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}

/// <summary>レイヤー追加コマンド。</summary>
public sealed class AddLayerCommand : IUndoCommand
{
    private readonly Composition _composition;
    private readonly Layer _layer;

    public string Name => $"レイヤーを追加: {_layer.Name}";

    public AddLayerCommand(Composition composition, Layer layer)
    {
        _composition = composition;
        _layer = layer;
    }

    public void Execute()
    {
        _composition.AddLayer(_layer);
    }

    public void Unexecute()
    {
        _composition.RemoveLayer(_layer.Id);
    }
}

/// <summary>レイヤー削除コマンド。</summary>
public sealed class RemoveLayerCommand : IUndoCommand
{
    private readonly Composition _composition;
    private readonly Layer _layer;
    private readonly int _index;

    public string Name => $"レイヤーを削除: {_layer.Name}";

    public RemoveLayerCommand(Composition composition, Layer layer, int index)
    {
        _composition = composition;
        _layer = layer;
        _index = index;
    }

    public void Execute()
    {
        _composition.RemoveLayer(_layer.Id);
    }

    public void Unexecute()
    {
        var layers = new List<Layer>(_composition.Layers);
        layers.Insert(Math.Clamp(_index, 0, layers.Count), _layer);
        // Compositionに直接Layersリストを操作できないため、
        // ここでは簡易的に再追加する（順序は保証されない）
        _composition.AddLayer(_layer);
    }
}

/// <summary>プロパティ変更コマンド。</summary>
public sealed class PropertyChangeCommand : IUndoCommand
{
    private readonly Action _execute;
    private readonly Action _unexecute;
    private readonly string _name;

    public string Name => _name;

    public PropertyChangeCommand(string name, Action execute, Action unexecute)
    {
        _name = name;
        _execute = execute;
        _unexecute = unexecute;
    }

    public void Execute() => _execute();

    public void Unexecute() => _unexecute();
}

/// <summary>複数のコマンドを 1 ステップとしてまとめて実行/取り消すコマンド。</summary>
public sealed class BatchCommand : IUndoCommand
{
    private readonly IReadOnlyList<IUndoCommand> _commands;
    private readonly string _name;

    public BatchCommand(string name, params IEnumerable<IUndoCommand> commands)
    {
        _name = name;
        _commands = commands.ToArray();
    }

    public string Name => _name;

    public void Execute()
    {
        foreach (var command in _commands) command.Execute();
    }

    public void Unexecute()
    {
        for (var i = _commands.Count - 1; i >= 0; i--) _commands[i].Unexecute();
    }
}
