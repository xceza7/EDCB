// CtrlCmdDef.cs をそのまま取り込むための穴埋め。
// EpgTimer では CtrlCmdDefEx.cs がこの基底クラスを与えているが、画面の型に依存するので取り込まない。
namespace EpgTimer
{
    public class AutoAddData
    {
        public virtual object DeepCloneObj() { return MemberwiseClone(); }
    }
    public partial class EpgAutoAddData : AutoAddData { }
    public partial class ManualAutoAddData : AutoAddData { }
}
