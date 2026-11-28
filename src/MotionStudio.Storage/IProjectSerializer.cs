namespace MotionStudio.Storage;

using MotionStudio.Core.Project;

/// <summary>
/// プロジェクトの保存・読み込みを抽象化するインターフェイス。
/// テスト容易性のためインターフェイス分離を行う。
/// </summary>
public interface IProjectSerializer
{
    /// <summary>
    /// プロジェクトを指定パスに保存する。
    /// </summary>
    /// <param name="project">保存対象のプロジェクト。</param>
    /// <param name="filePath">保存先ファイルパス (.oaffects)。</param>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> または <paramref name="filePath"/> が null。</exception>
    /// <exception cref="StorageException">保存中にエラーが発生した場合。</exception>
    void Save(Project project, string filePath);

    /// <summary>
    /// 指定パスからプロジェクトを読み込む。
    /// </summary>
    /// <param name="filePath">読み込み元ファイルパス (.oaffects)。</param>
    /// <returns>読み込まれたプロジェクト。</returns>
    /// <exception cref="FileNotFoundException">ファイルが存在しない場合。</exception>
    /// <exception cref="StorageException">読み込み中にエラーが発生した場合。</exception>
    Project Load(string filePath);
}
