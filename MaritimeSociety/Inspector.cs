using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MaritimeSociety
{
    public sealed partial class Main
    {
        // The inspector only projects the existing vessel and native actor records.
        // It must never recruit, pay, route, or advance maritime simulation.
        static void InstallInspector()
        {
            Text("ms_management_title","Maritime Management");
            Text("ms_management_tooltip","Captain, crew, staffing and ship operations");
            Patch(typeof(UnitWindow),"showInfo",Type.EmptyTypes,null,nameof(ShowMaritimeInspector));
        }

        static bool inspectorReported;
        static void ShowMaritimeInspector(UnitWindow __instance)
        {
            try {
                var view=__instance.GetComponent<MaritimeInspector>();
                if(view==null && !TryClass(SelectedUnit.unit,out _))return;
                if(view==null)view=__instance.gameObject.AddComponent<MaritimeInspector>();
                view.Refresh(__instance);
            } catch(Exception e){ReportInspector(e);}
        }
        static void ReportInspector(Exception e)
        {
            if(inspectorReported)return;
            inspectorReported=true;
            Debug.LogError("[MaritimeSociety] Inspector: "+e);
        }

        static Vessel InspectVessel(Actor a,out bool tracked)
        {
            tracked=false;
            if(!modEnabled||faulted||!Current(a)||!TryClass(a,out var kind))return null;
            if(ReferenceEquals(epoch,Native.Epoch(World.world)) && fleet.TryGetValue(a.getID(),out var existing)
                && ReferenceEquals(existing.Actor,a)&&ReferenceEquals(existing.Data,Native.Data(a))) {
                tracked=true;return existing;
            }
            // Saved assignments can be viewed while paused, even before this world's first pulse.
            return new Vessel(a,kind);
        }

        static Actor InspectOfficer(Vessel s,long id,bool captain)
        {
            if(id<=0||s==null)return null;
            Actor a=World.world.units.get(id);
            return Current(a)&&ReadLong(Native.Data(a),"assigned")==s.Id
                && a.hasTrait(captain?CaptainTrait(s.Kind):CrewTrait)?a:null;
        }

        // Explicit read-only contract for the ordinary Observatory. It is intentionally
        // separate from the UI and never calls EnsureEpoch, Scan, Service or a policy action.
        // A page is one main-thread snapshot, not a frozen multi-request census.
        public static object ReadMaritimeObservation(int offset,int limit)
        {
            const int scanLimit=100000, vesselLimit=2000, constructionLimit=100;
            if(offset<0||offset>vesselLimit||limit<1||limit>100)throw new ArgumentException("Maritime page bounds");
            if(!modEnabled||faulted||!Config.game_loaded||SmoothLoader.isLoading()||World.world?.units==null||Native.Epoch(World.world)==null)
                return new {state="unavailable",reason="Maritime Society is not ready"};
            bool epochReady=ReferenceEquals(epoch,Native.Epoch(World.world));
            int examined=0, total=0, aboard=0, ashore=0, vacant=0, uncertain=0, trackedCount=0,
                assignedCrew=0, aboardCrew=0, unverifiedCrew=0, requiredCrew=0, pirates=0, independent=0, atPort=0, seeking=0, waiting=0;
            int adultResidents=0,eligibleIdle=0,eligibleBusy=0,assignedResidents=0,unverifiedAssignments=0,qualifiedCaptains=0,qualifiedCrew=0;
            var byClass=new Dictionary<string,int>();
            var rows=new List<object>();
            bool complete=true;
            foreach(var a in World.world.units.units_only_alive)
            {
                if(examined==scanLimit||total==vesselLimit){complete=false;break;}
                examined++;
                if(!TryClass(a,out _)){
                    if(Current(a)&&a.isSapient()&&a.isAdult()&&SameRealm(a,a.city)){
                        adultResidents++;
                        long id=ReadLong(Native.Data(a),"assigned");
                        bool confirmedAssignment=epochReady&&id>0&&fleet.TryGetValue(id,out var employer)&&Current(employer.Actor)&&employer.IsOfficer(a);
                        bool working=epochReady&&journeys.TryGetValue(a.getID(),out var job)&&
                            ReferenceEquals(job.Worker,a)&&ReferenceEquals(job.Data,Native.Data(a))&&a.isTask(WorkTask);
                        if(confirmedAssignment||working)assignedResidents++;
                        else if(id>0)unverifiedAssignments++;
                        else if(nativeSafeResident(a,a.city)){
                            if(nativeIdle(a))eligibleIdle++;else eligibleBusy++;
                            if(HasCaptainCredential(a))qualifiedCaptains++;
                            else if(a.hasTrait(CrewTrait))qualifiedCrew++;
                        }
                    }
                    continue;
                }
                var v=InspectVessel(a,out bool tracked);
                if(v==null)continue;
                bool operations=tracked&&v.Serviced;
                if(operations)trackedCount++;
                var captain=InspectOfficer(v,v.Captain,true);
                string captainState=captain!=null?(v.Boarded(captain)?"aboard":"offboard"):
                    v.Captain==0?"unassigned":"unverified-assignment";
                switch(captainState){case "aboard":aboard++;break;case "offboard":ashore++;break;
                    case "unassigned":vacant++;break;default:uncertain++;break;}
                int required=MaritimeRules.Crew(v.Kind), assigned=0, onBoard=0, unknown=0;
                bool page=total>=offset&&total-offset<limit;
                var crew=page?new List<object>():null;
                foreach(long id in v.Crew)
                {
                    var member=InspectOfficer(v,id,false);
                    if(member!=null){assigned++;if(v.Boarded(member))onBoard++;}else unknown++;
                    if(page)crew.Add(OfficerObservation(v,member,id));
                }
                assignedCrew+=assigned;aboardCrew+=onBoard;unverifiedCrew+=unknown;requiredCrew+=required;
                if(v.Pirate)pirates++;else if(v.Independent)independent++;
                if(operations&&v.AtPort)atPort++;
                if(operations&&v.Seeking>0)seeking++;
                if(operations&&v.AtPort&&!CanMove(v))waiting++;
                string kind=v.Kind.ToString();
                byClass.TryGetValue(kind,out int n);byClass[kind]=n+1;
                total++;
                if(!page)continue;
                var stop=v.Plan.First;
                rows.Add(new {
                    id=v.Id,name=ObservationName(a.getName()),kind,asset=a.asset.id,
                    kingdom=a.kingdom?.data?.id,kingdom_name=ObservationName(a.kingdom?.data?.name),home=v.Home,
                    x=a.current_tile?.x,y=a.current_tile?.y,health=a.getHealth(),max_health=a.getMaxHealth(),
                    last_damage=operations&&v.LastDamageHP>0?(object)new {cause=v.LastDamage,hp=v.LastDamageHP,tick=v.LastDamageTick}:null,
                    pirate=v.Pirate,independent=v.Independent,tracked=operations,
                    captain_state=captainState,captain=OfficerObservation(v,captain,v.Captain),
                    crew,crew_required=required,crew_assigned=assigned,crew_aboard=onBoard,crew_unverified=unknown,
                    at_port=operations?(bool?)v.AtPort:null,can_move=operations?(bool?)CanMove(v):null,
                    council=operations?v.Council:null,solo=operations?(bool?)v.Solo:null,
                    speed_multiplier=operations?(float?)(CanMove(v)?v.Multiplier:0):null,
                    seeking_port=operations&&v.Seeking>0?(long?)v.Seeking:null,
                    recruitment_misses=v.Misses,route_held=operations?(bool?)v.RouteHeld:null,
                    itinerary=v.Plan.ToString(),next_stop=stop==null?null:(object)new {x=stop.X,y=stop.Y,purpose=stop.Purpose.ToString()},
                    petition=operations?ObservationName(v.Petition):null,hull_xp=ReadInt(v.Data,"xp"),built_by=ReadLong(v.Data,"built_by")
                });
            }
            var construction=new List<object>();
            int constructionChecked=0,constructionUnknown=0;
            if(epochReady)foreach(var entry in builds)
            {
                if(constructionChecked==constructionLimit)break;
                constructionChecked++;
                var w=entry.Value;
                if(w==null||!ExactCity(w.City)||!ReferenceEquals(w.Data,w.City.data)||!Current(w.Builder)||
                    w.Journey==null||!ReferenceEquals(w.Journey.Data,Native.Data(w.Builder))||
                    !journeys.TryGetValue(w.Builder.getID(),out var j)||!ReferenceEquals(j,w.Journey)||!w.Builder.isTask(WorkTask))
                {constructionUnknown++;continue;}
                construction.Add(new {city=w.City.getID(),city_name=ObservationName(w.City.data.name),
                    builder=w.Builder.getID(),builder_name=ObservationName(w.Builder.getName()),kind=w.Kind.ToString(),
                    x=w.Site?.x,y=w.Site?.y,channel=w.Channel,phase=!w.Journey.Arrived?"travel":w.Started<0?"awaiting-work":"building",
                    work_required=w.Work,work_elapsed=w.Started<0?0:Math.Max(0,Now-w.Started),
                    wood=w.Cost?.wood,metal=w.Cost?.common_metals});
            }
            var unrecorded=new Dictionary<string,int>();
            if(epochReady&&fleetReady)foreach(var kind in vesselClasses)unrecorded[kind.ToString()]=unrecordedHulls[(int)kind];
            return new {state="observed",scope="Current native actors and validated Maritime Society assignments; operational fields are last serviced state",
                scan_complete=complete,entries_examined=examined,scan_limit=scanLimit,vessel_limit=vesselLimit,
                offset,limit,next=offset+rows.Count<total?(int?)(offset+rows.Count):null,rows,
                summary=new {vessels=total,by_class=byClass,captains_aboard=aboard,captains_offboard=ashore,
                    captains_unassigned=vacant,captains_unverified=uncertain,crew_required=requiredCrew,
                    crew_assigned=assignedCrew,crew_aboard=aboardCrew,crew_unverified=unverifiedCrew,operations_observed=trackedCount,
                    at_port=atPort,seeking_port=seeking,waiting_at_port=waiting,pirates,independent},
                labor=new {adult_residents=adultResidents,eligible_idle=eligibleIdle,eligible_busy=eligibleBusy,
                    maritime_assigned=assignedResidents,unverified_assignments=unverifiedAssignments,qualified_captains_unassigned=qualifiedCaptains,qualified_crew_unassigned=qualifiedCrew,
                    scope="Native safe-admission and instantaneous idle state among current adult residents; not unemployment"},
                new_hulls_without_builder=unrecorded,
                hull_origin_scope="First sightings after initial scan, no recorded builder; not proof of spawn mechanism",
                construction_state=epochReady?"observed":"awaiting-world-scan",construction,
                construction_complete=epochReady&&constructionChecked==builds.Count&&constructionUnknown==0,
                construction_unverified=constructionUnknown};
        }

        static string ObservationName(string value)=>value==null?null:value.Length<=120?value:value.Substring(0,120);
        static object OfficerObservation(Vessel v,Actor a,long id)
        {
            if(id<=0)return null;
            if(a==null)return new {id,state="unverified-assignment"};
            return new {id,state=v.Boarded(a)?"aboard":"offboard",name=ObservationName(a.getName()),
                level=a.level,xp=ReadInt(Native.Data(a),"xp")};
        }

        public sealed class MaritimeInspector : MonoBehaviour
        {
            const string TabId="MaritimeManagement";
            const float SummaryHeight=13f;
            RectTransform adjustedRail;
            Vector3 railOffset,railApplied;
            static readonly AccessTools.FieldRef<WindowMetaTabButtonsContainer,List<WindowMetaTab>> TabList=
                AccessTools.FieldRefAccess<WindowMetaTabButtonsContainer,List<WindowMetaTab>>("_tabs");
            static readonly AccessTools.FieldRef<WindowMetaTab,WindowMetaTabButtonsContainer> TabOwner=
                AccessTools.FieldRefAccess<WindowMetaTab,WindowMetaTabButtonsContainer>("container");
            static readonly AccessTools.FieldRef<WindowMetaTab,CanvasGroup> TabCanvas=
                AccessTools.FieldRefAccess<WindowMetaTab,CanvasGroup>("_canvas_group");
            static readonly Action<WindowMetaTabButtonsContainer> Refill=(Action<WindowMetaTabButtonsContainer>)
                Delegate.CreateDelegate(typeof(Action<WindowMetaTabButtonsContainer>),AccessTools.DeclaredMethod(typeof(WindowMetaTabButtonsContainer),"refillTabsWithContent"));
            static readonly AccessTools.FieldRef<DragOrderContainer,bool> Dragging=
                AccessTools.FieldRefAccess<DragOrderContainer,bool>("is_anything_dragging");
            ScrollWindow scroll;
            WindowMetaTabButtonsContainer tabs;
            WindowMetaTab tab;
            RectTransform summary,summarySlot,healthRow,panel,panelSpacer;
            Text summaryText,headline,status,staffing,operations,petition,crewLabel;
            readonly Text[] crewRows=new Text[6];
            readonly Button[] crewButtons=new Button[6];
            Button summaryButton, captainButton;
            LayoutElement panelLayout;
            Text captainText;
            Actor rendered;
            float nextRefresh;
            bool visible,failed;
            static readonly Color Gold=new Color(1f,.70f,.20f);
            static readonly Color Ink=new Color(.95f,.94f,.90f);
            static readonly Color Muted=new Color(.76f,.77f,.73f);

            internal void Refresh(UnitWindow window)
            {
                if(failed)return;
                var s=InspectVessel(SelectedUnit.unit,out bool tracked);
                if(s==null) {SetVisible(false);return;}
                if(tab==null||scroll!=window.GetComponent<ScrollWindow>()) {
                    try {Build(window);}catch(Exception e){failed=true;ResetView();ReportInspector(e);return;}
                }
                if(tab==null)return;
                SetVisible(true);
                Render(s,tracked);
            }

            void Update()
            {
                if(scroll==null||ScrollWindow.getCurrentWindow()!=scroll||Time.unscaledTime<nextRefresh)return;
                nextRefresh=Time.unscaledTime+.4f;
                try {Refresh(GetComponent<UnitWindow>());}catch(Exception e){ReportInspector(e);}
            }

            void Build(UnitWindow window)
            {
                scroll=window.GetComponent<ScrollWindow>();
                tabs=scroll?.tabs;
                if(tabs==null||tabs.tab_default==null||scroll.transform_content==null)
                    throw new InvalidOperationException("Native unit tabs/content are unavailable.");
                var health=window.GetComponentInChildren<UnitHealthBarElement>(true);
                var stats=window.GetComponentInChildren<UnitStatsElement>(true);
                if(!FindSummaryPosition(health?.transform,stats?.transform,out Transform parent,out int after))
                    throw new InvalidOperationException("Native health/overview layout is unavailable.");
                var native=tabs.tab_default;
                var nativeRect=native.GetComponent<RectTransform>();
                if(nativeRect==null||native.transform.parent==null)throw new InvalidOperationException("Native unit rail unavailable.");
                // Use the game's own WindowMetaTab and tab renderer; do not clone any
                // other tab's persistent callbacks, content, or drag state.
                var button=new GameObject(TabId,typeof(RectTransform),typeof(CanvasGroup),typeof(Image),typeof(Button),typeof(TipButton));
                button.SetActive(false);
                var rt=button.GetComponent<RectTransform>();
                rt.SetParent(native.transform.parent,false);rt.anchorMin=nativeRect.anchorMin;rt.anchorMax=nativeRect.anchorMax;
                rt.pivot=nativeRect.pivot;rt.sizeDelta=nativeRect.sizeDelta;rt.anchoredPosition=nativeRect.anchoredPosition;
                var img=button.GetComponent<Image>();img.sprite=SpriteTextureLoader.getSprite("ui/tab_button_vertical")??native.GetComponent<Image>().sprite;
                img.type=Image.Type.Sliced;button.GetComponent<Button>().targetGraphic=img;
                var icon=new GameObject("Icon",typeof(RectTransform),typeof(Image));
                var iconRect=icon.GetComponent<RectTransform>();iconRect.SetParent(rt,false);
                iconRect.anchorMin=Vector2.zero;iconRect.anchorMax=Vector2.one;iconRect.offsetMin=new Vector2(4,4);iconRect.offsetMax=new Vector2(-4,-4);
                var iconImage=icon.GetComponent<Image>();iconImage.sprite=SpriteTextureLoader.getSprite("ui/Icons/iconBoat");
                iconImage.preserveAspect=true;iconImage.raycastTarget=false;
                var tip=button.GetComponent<TipButton>();tip.type="tip";tip.textOnClick="ms_management_title";
                tip.textOnClickDescription="ms_management_tooltip";tip.showOnClick=false;
                tab=button.AddComponent<WindowMetaTab>();TabCanvas(tab)=button.GetComponent<CanvasGroup>();
                TabOwner(tab)=tabs;tab.tab_elements=new List<Transform>();tab.tab_action=new WindowMetaTabEvent();
                tab.tab_action.AddListener(t=>{if(InspectVessel(SelectedUnit.unit,out _)!=null){tabs.showTab(t);SyncVisibility();}});
                TabList(tabs).Add(tab);
                var rail=button.GetComponentInParent<DragOrderContainer>(true);
                if(rail!=null){var drag=button.AddComponent<DragOrderElement>();drag.main_transform=rt;drag.can_be_dragged=true;}
                else if(native.transform.parent.GetComponent<LayoutGroup>()==null) {
                    float y=nativeRect.anchoredPosition.y;
                    foreach(Transform child in native.transform.parent)
                        if(child!=rt&&child.gameObject.activeSelf&&child is RectTransform r)y=Math.Min(y,r.anchoredPosition.y);
                    rt.anchoredPosition=new Vector2(nativeRect.anchoredPosition.x,y-nativeRect.rect.height-2);
                }

                healthRow=parent.GetChild(after) as RectTransform;
                summarySlot=Box(parent,"MaritimeCaptainSlot",SummaryHeight,false);
                summarySlot.SetSiblingIndex(after+1);
                summary=Box(summarySlot,"MaritimeCaptainSummary",SummaryHeight,true);
                summary.anchorMin=summary.anchorMax=summary.pivot=new Vector2(.5f,.5f);
                summary.anchoredPosition=Vector2.zero;
                FitSummary();
                summaryText=Label(summary,"Captain â€”",10,Gold,TextAnchor.MiddleCenter);
                summaryButton=summary.gameObject.AddComponent<Button>();summaryButton.targetGraphic=summary.GetComponent<Image>();
                summaryButton.onClick.AddListener(()=>OpenOfficer(-1));
                tabs.addTabContent(tabs.tab_default,summarySlot);
                // Native portrait/runes header remains on every tab. Put the
                // whole management panel inside a layout-owned scrolling slot.
                panelSpacer=Box(scroll.transform_content,"MaritimeManagementSlot",200,false);
                panelLayout=panelSpacer.GetComponent<LayoutElement>();
                FitRow(panelSpacer,200);
                panel=Box(panelSpacer,"MaritimeManagementPanel",200,false);
                panel.anchorMin=Vector2.zero;panel.anchorMax=Vector2.one;
                panel.offsetMin=new Vector2(10,0);panel.offsetMax=new Vector2(-10,0);
                var layout=panel.gameObject.AddComponent<VerticalLayoutGroup>();layout.padding=new RectOffset(4,4,4,4);
                layout.spacing=2;layout.childControlWidth=true;layout.childControlHeight=true;
                layout.childForceExpandWidth=true;layout.childForceExpandHeight=false;
                headline=Row("Maritime Management",18,Gold,false);
                status=Row("",17,Ink,false);
                captainText=Row("",16,Gold,true);captainButton=captainText.transform.parent.GetComponent<Button>();
                captainButton.onClick.AddListener(()=>OpenOfficer(-1));
                staffing=Row("",16,Ink,false);
                operations=Row("",38,Muted,false);
                petition=Row("",24,Gold,false);
                crewLabel=Row("Crew",16,Gold,false);
                for(int i=0;i<crewRows.Length;i++){
                    int position=i;
                    crewRows[i]=Row("",19,Ink,true);crewButtons[i]=crewRows[i].transform.parent.GetComponent<Button>();
                    crewButtons[i].onClick.AddListener(()=>OpenOfficer(position));
                }
                tabs.addTabContent(tab,panelSpacer);
                tabs.addTabShowCallback(OnTabShow);
                panelSpacer.gameObject.SetActive(false);summarySlot.gameObject.SetActive(false);
                button.SetActive(true);tab.toggleActive(true);
                StartCoroutine(RefreshRail(rail));
            }

            static bool FindSummaryPosition(Transform health,Transform stats,out Transform parent,out int after)
            {
                parent=null;after=-1;if(health==null||stats==null)return false;
                for(Transform row=health;row.parent!=null;row=row.parent){
                    Transform other=stats;
                    while(other!=null&&other.parent!=row.parent)other=other.parent;
                    if(other==null||other==row||row.parent.GetComponent<VerticalLayoutGroup>()==null)continue;
                    if(row.GetSiblingIndex()>=other.GetSiblingIndex())continue;
                    parent=row.parent;after=row.GetSiblingIndex();return true;
                }
                return false;
            }

            static RectTransform Box(Transform parent,string name,float height,bool background)
            {
                var go=new GameObject(name,typeof(RectTransform),typeof(LayoutElement));
                var r=go.GetComponent<RectTransform>();r.SetParent(parent,false);
                r.anchorMin=new Vector2(0,1);r.anchorMax=new Vector2(1,1);r.pivot=new Vector2(.5f,1);
                r.sizeDelta=new Vector2(0,height);
                var le=go.GetComponent<LayoutElement>();le.minHeight=height;le.preferredHeight=height;le.flexibleHeight=0;
                if(background){var img=go.AddComponent<Image>();img.sprite=SpriteTextureLoader.getSprite("ui/special/windowInnerSlicedRound");img.type=Image.Type.Sliced;}
                return r;
            }
            static Text Label(RectTransform parent,string value,int size,Color color,TextAnchor alignment)
            {
                var go=new GameObject("Text",typeof(RectTransform),typeof(Text));
                var r=go.GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;
                r.offsetMin=new Vector2(4,0);r.offsetMax=new Vector2(-4,0);
                var text=go.GetComponent<Text>();text.font=LocalizedTextManager.current_font;text.fontSize=size;text.color=color;
                text.alignment=alignment;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
                text.resizeTextForBestFit=true;text.resizeTextMinSize=7;text.resizeTextMaxSize=size;text.supportRichText=false;text.raycastTarget=false;
                text.text=value;return text;
            }
            Text Row(string value,float height,Color color,bool button)
            {
                var row=Box(panel,"MaritimeRow",height,button);
                if(button){var b=row.gameObject.AddComponent<Button>();b.targetGraphic=row.GetComponent<Image>();}
                return Label(row,value,10,color,TextAnchor.MiddleCenter);
            }

            IEnumerator RefreshRail(DragOrderContainer rail)
            {
                yield return null;
                if(rail!=null&&!Dragging(rail))rail.updateChildrenData();
                FitRail();
            }

            void SetVisible(bool show)
            {
                if(tab==null)return;
                if(!show){RestoreRail();if(tabs.getActiveTab()==tab)tabs.showTab(tabs.tab_default);}
                if(visible!=show) {
                    visible=show;
                    tab.toggleActive(show);tab.gameObject.SetActive(show);Refill(tabs);
                    StartCoroutine(RefreshRail(tab.GetComponentInParent<DragOrderContainer>(true)));
                }
                SyncVisibility();
            }
            void OnTabShow(WindowMetaTab _) => SyncVisibility();
            void ResetView()
            {
                RestoreRail();
                if(tabs!=null) {
                    tabs.removeTabShowCallback(OnTabShow);
                    if(tab!=null)TabList(tabs).Remove(tab);
                    if(summarySlot!=null)tabs.tab_default?.tab_elements.Remove(summarySlot);
                }
                if(tab!=null)Destroy(tab.gameObject);
                if(summarySlot!=null)Destroy(summarySlot.gameObject);
                if(panel!=null)Destroy(panel.gameObject);
                if(panelSpacer!=null)Destroy(panelSpacer.gameObject);
                tab=null;summary=null;panel=null;panelSpacer=null;visible=false;
            }
            void FitSummary()
            {
                FitRow(summarySlot,SummaryHeight);
                float width=healthRow!=null&&healthRow.rect.width>0?healthRow.rect.width:204f;
                if(summarySlot.rect.width>0)width=Math.Min(width,summarySlot.rect.width);
                summary.sizeDelta=new Vector2(Math.Min(204f,width),SummaryHeight);
            }
            // Move the native rail as a unit, leaving dragged ordering and tab sizes intact.
            // Measure relative to the actual frame so scaling/window placement cannot introduce gaps.
            void FitRail()
            {
                if(!visible||tab==null)return;
                var rail=tab.GetComponentInParent<DragOrderContainer>(true);
                if(rail!=null&&Dragging(rail))return;
                var rect=(rail!=null?rail.transform:tab.transform.parent) as RectTransform;
                var frame=scroll?.transform.Find("Background") as RectTransform;
                if(rect==null||frame==null||rect.parent==null||frame.IsChildOf(rect)||rect==frame)return;
                if(adjustedRail!=rect){RestoreRail();adjustedRail=rect;}
                if((rect.localPosition-railApplied).sqrMagnitude>.01f)railOffset=Vector3.zero;
                var button=tab.GetComponent<RectTransform>();
                var corners=new Vector3[4];button.GetWorldCorners(corners);
                float right=float.NegativeInfinity;
                foreach(var corner in corners)right=Math.Max(right,frame.InverseTransformPoint(corner).x);
                // The background includes a transparent bevel outside the painted body.
                float delta=frame.rect.xMin+4f-right;
                if(Math.Abs(delta)<.25f||Math.Abs(delta)>button.rect.width)return;
                var local=rect.parent.InverseTransformVector(frame.TransformVector(new Vector3(delta,0,0)));
                rect.localPosition+=local;railOffset+=local;railApplied=rect.localPosition;
            }
            void RestoreRail()
            {
                if(adjustedRail!=null&&(adjustedRail.localPosition-railApplied).sqrMagnitude<=.01f)adjustedRail.localPosition-=railOffset;
                adjustedRail=null;railOffset=Vector3.zero;
            }
            static void FitRow(RectTransform row,float height)
            {
                if(row==null)return;
                var parent=row.parent as RectTransform;var group=row.parent.GetComponent<VerticalLayoutGroup>();
                if(parent==null||group==null)return;
                float width=parent.rect.width-group.padding.horizontal;
                if(width<=0)width=204;
                width=Math.Min(width,224f);
                var le=row.GetComponent<LayoutElement>();
                // Never feed the parent's measured width back as its minimum.
                le.minWidth=0;le.preferredWidth=0;le.flexibleWidth=1;
                // Native layout groups with childControlWidth disabled re-anchor
                // children and use sizeDelta, not the stretched rectangle width.
                // Explicit dimensions preserve the native inline slot through layout.
                if(!group.childControlWidth||!group.childControlHeight) {
                    row.anchorMin=row.anchorMax=new Vector2(0,1);
                    var size=row.sizeDelta;
                    if(!group.childControlWidth)size.x=width;
                    if(!group.childControlHeight)size.y=height;
                    if(row.sizeDelta!=size)row.sizeDelta=size;
                }
            }
            void SyncVisibility()
            {
                if(tab==null)return;
                var active=tabs.getActiveTab();
                if(summarySlot!=null)summarySlot.gameObject.SetActive(visible&&active==tabs.tab_default);
                if(panelSpacer!=null)panelSpacer.gameObject.SetActive(visible&&active==tab);
            }
            static string State(Vessel s,Actor a)
            {
                if(a==null)return "Vacant";
                return s.Boarded(a)?"Aboard":"Offboard";
            }
            static string Name(Actor a)=>a==null?"Unassigned":a.getName();
            static string OfficerText(Vessel s,Actor a,string role)
            {
                return role+": "+Name(a)+(a==null?"":"  |  "+State(s,a)+"  |  Lv "+a.level+"  |  XP "+ReadInt(Native.Data(a),"xp"));
            }
            void Render(Vessel s,bool tracked)
            {
                rendered=s.Actor;FitSummary();FitRail();
                var captain=InspectOfficer(s,s.Captain,true);
                summaryText.text="Captain: "+Name(captain)+(captain==null?"":" ("+State(s,captain)+")");
                summaryButton.interactable=captain!=null;
                if(tabs.getActiveTab()!=tab)return;
                headline.text="Maritime Management";
                status.text=s.Kind+" vessel  |  "+(s.Pirate?"Pirate":s.Independent?"Unaffiliated":"Kingdom affiliation: "+(s.Actor.kingdom?.data?.name??"None"));
                captainText.text=OfficerText(s,captain,"Captain");captainButton.interactable=captain!=null;
                int aboard=0,assigned=0,maximum=MaritimeRules.Crew(s.Kind);
                for(int i=0;i<crewRows.Length;i++){
                    bool slot=i<maximum;
                    crewRows[i].transform.parent.gameObject.SetActive(slot);
                    if(!slot)continue;
                    Actor member=i<s.Crew.Count?InspectOfficer(s,s.Crew[i],false):null;
                    if(member!=null){assigned++;if(s.Boarded(member))aboard++;}
                    crewRows[i].text=OfficerText(s,member,"Crew "+(i+1));
                    crewButtons[i].interactable=member!=null;
                }
                staffing.text=maximum==0?"No crew required":"Crew aboard: "+aboard+"/"+maximum+"  |  Assigned: "+assigned;
                operations.text=tracked?(s.AtPort?"At port":"At sea")+"  |  "+s.Council+
                    "\nSpeed: "+(CanMove(s)?s.Multiplier*100f:0f).ToString("0")+"%  |  Stops: "+s.Plan.Count+ "\nHull XP: "+ReadInt(s.Data,"xp")+"  |  Damage resistance: "+(MaritimeRules.HullResistance(ReadInt(s.Data,"xp"))*100f).ToString("0.#")+"%":"Awaiting maritime update";
                bool hasPetition=!string.IsNullOrEmpty(s.Petition);
                petition.transform.parent.gameObject.SetActive(hasPetition);
                if(hasPetition)petition.text=s.Petition;
                crewLabel.transform.parent.gameObject.SetActive(maximum>0);
                float height=8+18+17+16+16+38+2*5+(hasPetition?26:0)+(maximum==0?0:18+21*maximum);
                if(Math.Abs(panelLayout.preferredHeight-height)>.5f) {
                    panelLayout.minHeight=height;panelLayout.preferredHeight=height;
                    LayoutRebuilder.MarkLayoutForRebuild(panelSpacer);
                }
                FitRow(panelSpacer,height);
            }
            void OpenOfficer(int slot)
            {
                var s=InspectVessel(SelectedUnit.unit,out _);
                if(s==null||!ReferenceEquals(s.Actor,rendered))return;
                long id=slot<0?s.Captain:slot<s.Crew.Count?s.Crew[slot]:0;
                var a=InspectOfficer(s,id,slot<0);
                if(a!=null)ActionLibrary.openUnitWindow(a);
            }
        }
    }
}
