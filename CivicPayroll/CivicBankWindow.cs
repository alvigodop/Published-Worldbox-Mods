using System;
using System.Linq;
using NeoModLoader.General.UI.Prefabs;
using NeoModLoader.General.UI.Window;
using UnityEngine;
using UnityEngine.UI;

namespace DivineDynasties.CivicPayroll
{
    // One native scroll window in the opt-in mod. No HTTP, Harmony UI hook or always-on scan.
    internal sealed class CivicBankKey : MonoBehaviour
    {
        private static Actor waitingActor;
        private static ActorData waitingData;
        private static MapStats waitingEpoch;
        private static CivicBankWindow waitingWindow;
        private static ScrollWindow waitingPrevious;
        private static float waitingDeadline;
        private static string openState="idle";
        internal static string OpenState => openState;

        private void Update()
        {
            if (waitingActor!=null) AdvanceOpen();
            if (!CashSettlementAuthority.WorldReady() || !Config.paused || !Input.GetKeyDown(KeyCode.B) ||
                !(Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))) return;
            TryOpenSelected();
        }

        internal static bool TryOpenSelected()
        {
            if (!CivicPayrollMod.HasCivicBanking() || !CashSettlementAuthority.WorldReady() || !Config.paused)
                return false;
            var actor=SelectedUnit.unit;
            if (SelectedUnit.multipleSelected() || !NativeCivicBank.ActorCurrent(actor)) return false;
            if (waitingActor!=null)
            {
                if (!ReferenceEquals(actor,waitingActor)) Clear("selection-changed");
                else return true;
            }
            if (ScrollWindow.isAnimationActive()) { openState="busy-before-request"; return false; }
            waitingPrevious=ScrollWindow.getCurrentWindow();
            var window=CivicBankWindow.Instance ?? CivicBankWindow.CreateWindow("dd_civic_bank","dd_civic_bank_title");
            if (window==null) { openState="create-failed"; return false; }
            waitingActor=actor; waitingData=actor.data; waitingEpoch=World.world.map_stats;
            waitingDeadline=Time.realtimeSinceStartup+3f; waitingWindow=window;
            openState="waiting-native-layout";
            AdvanceOpen();
            return openState=="visible" || waitingActor!=null;
        }

        private static void AdvanceOpen()
        {
            if (!CashSettlementAuthority.WorldReady() || !Config.paused ||
                !ReferenceEquals(World.world.map_stats,waitingEpoch) || !ReferenceEquals(SelectedUnit.unit,waitingActor) ||
                SelectedUnit.multipleSelected() || !NativeCivicBank.ActorCurrent(waitingActor) ||
                !ReferenceEquals(waitingActor.data,waitingData))
            { Clear("selection-or-world-changed"); return; }
            var current=ScrollWindow.getCurrentWindow();
            if (current!=null && current!=waitingPrevious && !ScrollWindow.isCurrentWindow(CivicBankWindow.WindowId))
            { Clear("another-window-opened"); return; }
            if (Time.realtimeSinceStartup>waitingDeadline)
            { Clear("native-window-timeout"); return; }
            // NML's create(true) enqueues a native hide animation. An immediate showWindow
            // silently returns while that hide is active; let native Unity finish it.
            if (ScrollWindow.isAnimationActive()) return;
            var window=waitingWindow;
            if (window==null) { Clear("window-destroyed"); return; }
            window.Select(waitingActor);
            if (!ScrollWindow.isCurrentWindow(CivicBankWindow.WindowId))
                ScrollWindow.showWindow(CivicBankWindow.WindowId,true,false);
            Clear(ScrollWindow.isCurrentWindow(CivicBankWindow.WindowId) ?
                "visible" : "native-show-declined");
        }

        private static void Clear(string state)
        {
            waitingActor=null; waitingData=null; waitingEpoch=null; waitingWindow=null; waitingPrevious=null;
            openState=state;
        }
    }


    internal sealed class CivicBankWindow : SingleAutoLayoutWindow<CivicBankWindow>
    {
        private Actor actor;
        private Kingdom bank;
        private MapStats epoch;
        private Kingdom[] banks = Array.Empty<Kingdom>();
        private int amount=1, index;
        private CivicBankApproval pending;
        private Text details;
        private string message;
        private bool needsOpenRefresh;
        private Kingdom[] peers=Array.Empty<Kingdom>();
        private int peerIndex;
        private NativeCivicBank.RealmOffer realmOffer;
        private SimpleButton nextPeer, lend, repay, confirmRealm, cancelRealm;
        private readonly System.Collections.Generic.List<SimpleButton> actions = new System.Collections.Generic.List<SimpleButton>();

        protected override void Init()
        {
            var label=Button("Select a citizen and pause.", () => {}, new Vector2(255,84));
            label.SetInteractable(false);
            details=label.Text;
            details.resizeTextForBestFit=true;
            details.resizeTextMinSize=6;
            details.resizeTextMaxSize=12;
            details.supportRichText=false;
            Button("Change bank", NextBank);
            Button("-10", () => Amount(-10));
            Button("-1", () => Amount(-1));
            Button("+1", () => Amount(1));
            Button("+10", () => Amount(10));
            foreach(var op in new[]{BankOperation.Deposit,BankOperation.Withdraw,BankOperation.Borrow,BankOperation.Repay})
            {
                var exact=op;
                actions.Add(Button(op.ToString(), () => Arm(exact)));
            }
            Button("Confirm exact transaction", Confirm);
            Button("Cancel pending action", () => { Cancel(); message="Cancelled."; Refresh(); });
            nextPeer=Button("Change eligible borrower", () => {
                if (peers.Length>1) peerIndex=(peerIndex+1)%peers.Length;
                Refresh();
            });
            lend=Button("Lender approves loan terms", () => ArmRealm(BankOperation.LendRealm));
            repay=Button("Lender approves repayment", () => ArmRealm(BankOperation.RepayRealm));
            confirmRealm=Button("Borrower confirms same terms", ConfirmRealm);
            cancelRealm=Button("Cancel realm approval", () => {
                realmOffer?.Once.Cancel(); realmOffer=null; message="Realm approval cancelled."; Refresh();
            });
        }

        private SimpleButton Button(string label,UnityEngine.Events.UnityAction action,Vector2 size=default)
        {
            var result=SimpleButton.Instantiate(ContentTransform,false,"dd-bank-"+label);
            result.Setup(action,null,label,size==default ? new Vector2(230,18) : size,null,null);
            return result;
        }

        internal void Select(Actor a)
        {
            Cancel();
            actor=a; epoch=World.world.map_stats; bank=a.kingdom;
            // Read actual historic account claims only on deliberate open; bounded, no frame scan.
            banks=World.world.kingdoms.list.Take(192)
                .Where(k => !ReferenceEquals(k,bank) && NativeCivicBank.Snapshot(k,a,out var s) &&
                    (s.Claim > 0 || s.Debt > 0)).Prepend(bank).ToArray();
            index=0; amount=1; message=null; needsOpenRefresh=true;
            peers=NativeCivicBank.ConstitutionalKing(a) && NativeCivicBank.HasRealmPolicy()
                ? World.world.kingdoms.list.Take(192).Where(k =>
                    NativeCivicBank.RealmEligible(a.kingdom,k) && NativeCivicBank.ConstitutionalKing(k.king)).ToArray()
                : Array.Empty<Kingdom>();
            peerIndex=0;
            Refresh();
        }

        public override void OnNormalEnable() { base.OnNormalEnable(); Refresh(); }
        private void LateUpdate()
        {
            // Defer the first passive refresh until native ScrollWindow records itself current.
            if (needsOpenRefresh && ScrollWindow.isCurrentWindow(WindowId))
            { needsOpenRefresh=false; Refresh(); }
        }
        public override void OnNormalDisable()
        {
            Cancel();
            base.OnNormalDisable();
        }

        private void NextBank()
        {
            if (banks.Length <2) return;
            Cancel(); index=(index+1)%banks.Length; bank=banks[index];
            message=null;
            Refresh();
        }

        private void Amount(int delta)
        {
            Cancel(); amount=Math.Max(1,Math.Min(BankBook.Limit,amount+delta)); message=null; Refresh();
        }

        private void Cancel() { pending?.Cancel(); pending=null; }
        private bool Active() => CashSettlementAuthority.WorldReady() && Config.paused &&
            !CashSettlementAuthority.Blocked && ScrollWindow.isCurrentWindow(WindowId) &&
            !SelectedUnit.multipleSelected() && ReferenceEquals(World.world.map_stats,epoch) &&
            ReferenceEquals(SelectedUnit.unit,actor) && NativeCivicBank.ActorCurrent(actor);

        private void Arm(BankOperation op)
        {
            Cancel();
            if (!Active() || !NativeCivicBank.Snapshot(bank,actor,out var snap))
            { message="Inspect the same living citizen in the paused world."; Refresh(); return; }
            if (!NativeCivicBank.CanPerson(bank,actor,op,amount))
            { message="Cannot settle this amount from existing cash, reserve or claim."; Refresh(); return; }
            var a=actor; var k=bank; int n=amount;
            pending=new CivicBankApproval(Time.realtimeSinceStartup,
                () => Active() && ReferenceEquals(actor,a) && ReferenceEquals(bank,k) && amount==n &&
                    NativeCivicBank.Snapshot(k,a,out var current) && snap.Same(current),
                () => NativeCivicBank.Person(k,a,op,n));
            message=op+" "+n+" coins. Confirm within 30 seconds, or cancel.";
            Refresh();
        }

        private void Confirm()
        {
            var one=pending; pending=null;
            var status=one?.Confirm(Time.realtimeSinceStartup) ?? VerifiedWalletTransfer.Status.Invalid;
            message=status==VerifiedWalletTransfer.Status.Transferred ? "Settled." :
                status==VerifiedWalletTransfer.Status.Hold ? "Held: wallet state needs review. Do not retry." :
                status==VerifiedWalletTransfer.Status.Reconciled ? "Could not settle; original balances restored." :
                "Not settled. Reopen or review the current balances.";
            Refresh();
        }

        private void ArmRealm(BankOperation op)
        {
            if (!Active() || peers.Length==0) return;
            realmOffer?.Once.Cancel();
            realmOffer=NativeCivicBank.ArmRealm(actor,peers[peerIndex],op,amount,Time.realtimeSinceStartup);
            message=realmOffer==null?"Exact realm terms unavailable.":"Lender approved. Select the borrower ruler and reopen within 30 seconds.";
            Refresh();
        }

        private void ConfirmRealm()
        {
            if (!Active() || realmOffer==null || !ReferenceEquals(actor,realmOffer.Receiver)) return;
            var one=realmOffer;
            realmOffer=null;
            var result=one.Once.Confirm(Time.realtimeSinceStartup);
            message=result==VerifiedWalletTransfer.Status.Transferred ? "Realm principal settled." :
                result==VerifiedWalletTransfer.Status.Hold ? "Held. Do not retry." : "No realm transfer settled.";
            Refresh();
        }

        private static void UiShow(SimpleButton b,bool shown)
        {
            if (b!=null && b.gameObject.activeSelf!=shown) b.gameObject.SetActive(shown);
        }

        private void Refresh()
        {
            if (details==null) return;
            if (realmOffer!=null && !realmOffer.Once.Pending(Time.realtimeSinceStartup))
            { realmOffer.Once.Cancel(); realmOffer=null; }
            bool isActive=Active();
            bool canOffer=isActive && NativeCivicBank.ConstitutionalKing(actor) && peers.Length>0 &&
                NativeCivicBank.RealmEligible(actor.kingdom,peers[peerIndex]);
            UiShow(nextPeer,canOffer);
            UiShow(lend,canOffer);
            UiShow(repay,canOffer);
            UiShow(confirmRealm,isActive && realmOffer!=null && ReferenceEquals(realmOffer.Receiver,actor));
            UiShow(cancelRealm,realmOffer!=null);
            if (!Active() || !NativeCivicBank.Snapshot(bank,actor,out var s))
            {
                details.text=(message == null ? "" : message+"\n")+"Pause and inspect a single living citizen, then Alt+B.";
                foreach(var a in actions) a.SetInteractable(false);
                return;
            }
            details.text=actor.data.name+" #"+actor.getID()+"  |  "+bank.data.name+" #"+bank.getID()+"\n"+
                $"Cash {s.Wallet}   Deposited {s.Claim}   Owed {s.Debt}   Reserve {s.Reserve}\n"+
                $"Amount {amount}"+(message==null?"":"  |  "+message)+
                (canOffer ? "\nBorrower: "+peers[peerIndex].data.name+" #"+peers[peerIndex].getID() : "")+
                (realmOffer==null ? "" : "\n"+realmOffer.Text+" (borrower confirmation required)");
            bool home=ReferenceEquals(actor.kingdom,bank);
            for(int i=0;i<actions.Count;i++) actions[i].SetInteractable(i%2==1 || home);
        }
    }
}

