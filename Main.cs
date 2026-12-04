using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using DV.Items;
using DV.Items.Snapping;
using DV.CabControls;
using DV.CabControls.Spec;
using DV.Customization;
using DV.Customization.Gadgets;
using DV.Customization.Gadgets.Implementations;
using DV.Interaction;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityModManagerNet;

[assembly: AssemblyVersion("1.0.0.0")]
namespace BetterBoomboxMounts
{
    public enum Position { Top, Rear, Bottom }
    public static class Main
    {
        internal static UnityModManager.ModEntry.ModLogger Log;
        internal static readonly FieldInfo SnapType = AccessTools.Field(typeof(ItemSnapPointBase), "snapPointType");
        internal const string SaveKey = "BetterRadioMounts";
        internal static bool IsRadio(ItemBase item)
        {
            return item != null && item.gameObject.name.Split('(')[0].Trim().Equals("Boombox", StringComparison.OrdinalIgnoreCase);
        }
        internal static int Mask(GadgetBase mount)
        {
            if (!mount) return 0;
            // Verified prefab identifiers in the installed Build 99 resources file.
            string n = mount.gameObject.name.Split('(')[0].Trim();
            switch (n)
            {
                case "MountLong_Gadget": case "MountVeryLong_Gadget": case "MountSquareVeryLong_Gadget": return 7;
                case "MountSquare_Gadget": return 6;
                case "MountSquareBig_Gadget": case "Mount70Long_Gadget": case "Mount90SquareBig_Gadget": return 2;
                default: return 0;
            }
        }
        public static bool Load(UnityModManager.ModEntry entry)
        {
            Log = entry.Logger;
            try {
                new Harmony(entry.Info.Id).PatchAll(Assembly.GetExecutingAssembly());

                Log.Log("Better Boombox Mounts loaded. Native collision checks, precision radio geometry and adaptive rear placement enabled.");
                return true;
            } catch (Exception e) { Log.Error(e.ToString()); return false; }
        }
        internal static RadioPoint Ensure(Mount mount)
        {
            if (!mount || Mask(mount.ThisGadget)==0) return null;
            var existing = mount.GetComponentInChildren<RadioPoint>(true);
            if (existing) return existing;
            var surface = mount.GetComponentInChildren<FlatSurfaceAttachmentOption>(true);
            if (!surface) { Log.Warning("No flat attachment option on " + mount.name); return null; }
            var go = new GameObject("BetterBoomboxMounts_RigidPoint");
            go.SetActive(false);
            go.layer = 27; // Same item interaction layer as native Hanger point.
            go.transform.SetParent(surface.transform, false);
            var collider = go.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            // Match the measured stock mounting hardware, with a small aim margin.
            // FlatSurfaceAttachmentOption.attachmentAreaMax is an allowed gadget
            // envelope, not the actual physical size of the bar or plate.
            Vector2 footprint;
            switch(mount.ThisGadget.gameObject.name.Split('(')[0].Trim())
            {
                case "MountLong_Gadget": footprint=new Vector2(.20f,.035f);break;
                case "MountVeryLong_Gadget":
                case "MountSquareVeryLong_Gadget": footprint=new Vector2(.60f,.035f);break;
                case "MountSquare_Gadget": footprint=new Vector2(.08f,.08f);break;
                case "MountSquareBig_Gadget": footprint=new Vector2(.20f,.20f);break;
                case "Mount90SquareBig_Gadget": footprint=new Vector2(.16f,.11f);break;
                default: footprint=new Vector2(.08f,.155f);break; // slanted arm
            }
            collider.size=new Vector3(footprint.x+.03f,footprint.y+.03f,.07f);
            collider.center=new Vector3(0,0,-.03f);
            var target = go.AddComponent<ItemUseTarget>();
            target.targetColliders = new Collider[] { collider };
            var point = go.AddComponent<RadioPoint>();
            point.Configure(mount, collider);
            go.SetActive(true);
            mount.ThisGadget.ForceRemoveCalled += point.OnMountRemoval;
            return point;
        }
    }

    public sealed class RadioPoint : SnapPointGadget
    {
        internal Mount Owner;
        internal Position Side;
        internal int Turn;
        internal bool HasRearOffset;
        internal Vector2 RearOffset;
        internal bool Restoring;
        internal BoxCollider TargetCollider;
        private readonly Collider[] overlapBuffer=new Collider[64];
        private ItemBase geometryItem;
        private Collider[] geometry;
        private MeshFilter[] visualGeometry;
        private static int lastPhysicsSync=-1;
        protected override bool DisallowInteractionOnSnap { get { return false; } }
        internal void Configure(Mount owner, BoxCollider collider)
        {
            Owner = owner;
            TargetCollider = collider;
            RadioPlacement.Register(this);
            gadgetBase = owner.ThisGadget;
            Main.SnapType.SetValue(this, SnapPointTypes.Hanger);
            snapPointTarget = transform;
        }
        internal bool AcceptsRadio(SnappableItem item)
        {
            return item && Main.IsRadio(item.Item) && Owner && !item.IsSnapped && Main.Mask(gadgetBase)!=0;
        }
        internal bool MountReady(SnappableItem item, bool force)
        {
            if (!AcceptsRadio(item) || !gadgetBase.Custom || Owner.MountedGadget || SnappedItem) return false;
            var drill = gadgetBase.GetComponent<Drillable>();
            if (!force && (!drill || drill.AttachedPointCount <= 0)) return false;
            return base.CanSnapCheck(item, force);
        }
        public override bool CanSnapCheck(SnappableItem item, bool force)
        {
            if (!MountReady(item, force)) return false;
            if (Restoring) return (Main.Mask(gadgetBase)&(1<<(int)Side))!=0;
            var selected=RadioPlacement.GetAttachSelection(this,item);
            return (Main.Mask(gadgetBase)&(1<<(int)selected.Side))!=0 && (force || Clear(item.Item, selected));
        }
        public override bool SnapItem(ItemBase item, bool force)
        {
            if (!Restoring)
            {
                if (!item || !item.SnappableItem) return false;
                var selected=RadioPlacement.GetAttachSelection(this,item.SnappableItem);
                Side=selected.Side; Turn=selected.Turn; HasRearOffset=selected.HasRearOffset; RearOffset=selected.RearOffset;
            }
            bool ok=base.SnapItem(item,force);
            if(ok) RadioPlacement.End();
            return ok;
        }
        internal ValueTuple<Vector3,Quaternion> Pose(ItemBase item)
        {
            return Pose(item,new Placement(Side,Turn){HasRearOffset=HasRearOffset,RearOffset=RearOffset});
        }
        internal ValueTuple<Vector3,Quaternion> Pose(ItemBase item,Placement placement)
        {
            // Radio prefab front is +Z, top is +Y. Native hanger anchor at y=.2973.
            // Main body BoxCollider center (0,.126,.008), size (.5,.252,.115).
            Vector3 anchor;
            Vector3 normal = -transform.forward;
            Vector3 tangent = Quaternion.AngleAxis(placement.Turn*90, normal) * transform.up;
            Quaternion rotation;
            if (placement.Side == Position.Top)
            {
                anchor = new Vector3(0,0.312f,-0.019f);
                rotation = Quaternion.LookRotation(tangent,-normal);
            }
            else if (placement.Side == Position.Bottom)
            {
                anchor = new Vector3(0,0f,0.008f);
                rotation = Quaternion.LookRotation(tangent,normal);
            }
            else
            {
                anchor = new Vector3(0,0.126f,-0.0495f);
                rotation = Quaternion.LookRotation(normal,tangent);
            }
            Vector3 position=transform.position + normal*0.003f - rotation*Vector3.Scale(anchor,item.transform.lossyScale);
            // The short angled/upright bracket is attached to a backing plane.
            // For a quarter-turn its centered radio can overhang through that
            // plane. Slide the RADIO along the flat mounting face, not away
            // from it, so the contact stays on the rear panel.
            string name=gadgetBase.gameObject.name.Split('(')[0].Trim();
            if(placement.Side==Position.Rear && placement.HasRearOffset)
                position+=rotation*Vector3.Scale(new Vector3(placement.RearOffset.x,placement.RearOffset.y,0),item.transform.lossyScale);
            else if(placement.Side==Position.Rear && (name=="Mount70Long_Gadget" || name=="Mount90SquareBig_Gadget"))
                position=ClearBracketBacking(item,position,rotation,normal);
            return new ValueTuple<Vector3,Quaternion>(position,rotation);
        }

        private Collider[] Geometry(ItemBase item)
        {
            if(geometryItem!=item || geometry==null)
            {
                geometryItem=item;
                geometry=item.GetComponentsInChildren<Collider>(true);
                visualGeometry=item.GetComponentsInChildren<MeshFilter>(true).Where(f=>IsPhysicalDetail(item,f)).ToArray();
            }
            return geometry;
        }
        private static bool MainBodyOrHandle(ItemBase item,Collider c)
        {
            var parent=c.transform.parent;
            return parent && parent.parent==item.transform &&
                (parent.name=="Base" || parent.name=="Handle");
        }
        private static bool IsPhysicalDetail(ItemBase item,MeshFilter f)
        {
            if(!f || !f.sharedMesh) return false;
            var root=f.transform;
            while(root.parent && root.parent!=item.transform) root=root.parent;
            if(root.parent!=item.transform) return false;
            string n=root.name;
            // Interaction colliders are much larger than the physical controls
            // (the antenna grab capsule in particular). Use visible mesh bounds.
            if(n=="Antenna") return f.name=="antenna_LOD0";
            return n=="CassetteSlotDoor" || n.StartsWith("Button_") || n.StartsWith("Knob_");
        }
        private static Vector3 Abs(Vector3 v)
        {
            return new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));
        }
        private static float Support(Quaternion rotation,Vector3 half,Vector3 axis)
        {
            return Mathf.Abs(Vector3.Dot(rotation*Vector3.right,axis))*half.x
                + Mathf.Abs(Vector3.Dot(rotation*Vector3.up,axis))*half.y
                + Mathf.Abs(Vector3.Dot(rotation*Vector3.forward,axis))*half.z;
        }
        // Project the live part's current relative transform into the proposed
        // item root pose without moving or enabling the actual radio.
        private static Vector3 AtPose(ItemBase item,Vector3 world,ValueTuple<Vector3,Quaternion> pose)
        {
            return pose.Item1+(pose.Item2*Quaternion.Inverse(item.transform.rotation))*(world-item.transform.position);
        }
        private static Quaternion AtPose(ItemBase item,Quaternion world,ValueTuple<Vector3,Quaternion> pose)
        {
            return pose.Item2*Quaternion.Inverse(item.transform.rotation)*world;
        }
        private Vector3 ClearBracketBacking(ItemBase item,Vector3 position,Quaternion rotation,Vector3 normal)
        {
            Vector3 baseOut=-gadgetBase.transform.forward;
            Vector3 slide=Vector3.ProjectOnPlane(baseOut,normal);
            if(slide.sqrMagnitude<0.01f) return position;
            slide.Normalize();
            float projection=Vector3.Dot(slide,baseOut);
            if(projection<0.1f) return position;
            var pose=new ValueTuple<Vector3,Quaternion>(position,rotation);
            float nearest=float.PositiveInfinity;
            // Native body and three handle colliders determine the structural
            // envelope. Antenna/controls are checked by collision queries below,
            // but do not silently change the saved mounting geometry.
            foreach(var c in Geometry(item))
            {
                var box=c as BoxCollider;
                if(!box || !MainBodyOrHandle(item,c)) continue;
                Vector3 center=AtPose(item,box.transform.TransformPoint(box.center),pose);
                Quaternion q=AtPose(item,box.transform.rotation,pose);
                Vector3 half=Vector3.Scale(box.size*.5f,Abs(box.transform.lossyScale));
                nearest=Mathf.Min(nearest,Vector3.Dot(center-gadgetBase.transform.position,baseOut)-Support(q,half,baseOut));
            }
            if(float.IsInfinity(nearest) || nearest>=.008f) return position;
            float travel=(.008f-nearest)/projection;
            // Keep the mounting center at least 3 mm inside the rear face.
            // The radio remains attached to the flat arm, rather than floating.
            Vector3 local=Quaternion.Inverse(rotation)*slide;
            Vector3 scale=Abs(item.transform.lossyScale);
            float limit=float.PositiveInfinity;
            if(Mathf.Abs(local.x)>.0001f) limit=Mathf.Min(limit,.247f*scale.x/Mathf.Abs(local.x));
            if(Mathf.Abs(local.y)>.0001f) limit=Mathf.Min(limit,.123f*scale.y/Mathf.Abs(local.y));
            return position+slide*Mathf.Min(travel,limit);
        }

        // Native gadget placement tests the detailed placement meshes, not
        // broad train-interior/walkable physics proxies. Include loose items.
        private static readonly int PlacementMask=DV.Layers.ToLayerMask(
            GadgetSystemUtility.GadgetPlacementQueryLayerMask
            | DV.Layers.DVLayerMask.World_Item | DV.Layers.DVLayerMask.Grabbed_Item);
        private const float ContactTolerance=.005f;
        internal string Blocker { get; private set; }
        private bool BoxClear(ItemBase item,ValueTuple<Vector3,Quaternion> pose,Transform t,Vector3 center,Vector3 half)
        {
            half=Vector3.Scale(half,Abs(t.lossyScale));
            half=Vector3.Max(half-Vector3.one*ContactTolerance,Vector3.one*.001f);
            int count=Physics.OverlapBoxNonAlloc(AtPose(item,t.TransformPoint(center),pose),half,overlapBuffer,
                AtPose(item,t.rotation,pose),PlacementMask,QueryTriggerInteraction.Ignore);
            if(count==overlapBuffer.Length){Blocker="crowded space";return false;}
            for(int i=0;i<count;i++)
            {
                var hit=overlapBuffer[i];
                if(!hit || hit.transform.IsChildOf(item.transform)) continue;
                Blocker=hit.gameObject.name;
                return false;
            }
            return true;
        }
        internal bool Clear(ItemBase item, Placement selected)
        {
            Blocker=null;
            CustomizationPlacementMeshes.EnsurePlacingMeshesAreActive();
            if(lastPhysicsSync!=Time.frameCount){Physics.SyncTransforms();lastPhysicsSync=Time.frameCount;}
            var pose=Pose(item,selected);
            // Use actual body and handle boxes, not oversized interaction proxies.
            foreach(var c in Geometry(item))
            {
                var box=c as BoxCollider;
                if(!box || !MainBodyOrHandle(item,c) || c.isTrigger) continue;
                if(!BoxClear(item,pose,box.transform,box.center,box.size*.5f)) return false;
            }
            // Actual antenna, controls and cassette door dimensions/poses.
            if(visualGeometry!=null)
                foreach(var f in visualGeometry)
                {
                    if(!f || !f.sharedMesh || !f.gameObject.activeInHierarchy) continue;
                    Bounds b=f.sharedMesh.bounds;
                    if(!BoxClear(item,pose,f.transform,b.center,b.extents)) return false;
                }
            return true;
        }

        internal bool TryFindClearRear(ItemBase item,Placement requested,out Placement result)
        {
            result=requested;
            if(Clear(item,requested)) return true;
            if(requested.Side!=Position.Rear) return false;
            string name=gadgetBase.gameObject.name.Split('(')[0].Trim();
            if(name!="MountSquareBig_Gadget" && name!="MountSquare_Gadget" && name!="Mount90SquareBig_Gadget") return false;
            // Find the closest clear pose by moving only within the rear contact
            // plane. The mount center must remain on the stock rear panel.
            const float maxX=.247f,maxY=.123f;
            var centered=new Placement(requested.Side,requested.Turn){HasRearOffset=true,RearOffset=Vector2.zero};
            var centerPose=Pose(item,centered);
            var preferredPose=Pose(item,requested);
            Vector3 local=Quaternion.Inverse(centerPose.Item2)*(preferredPose.Item1-centerPose.Item1);
            Vector3 scale=Abs(item.transform.lossyScale);
            var preferred=new Vector2(Mathf.Clamp(local.x/Mathf.Max(.001f,scale.x),-maxX,maxX),
                Mathf.Clamp(local.y/Mathf.Max(.001f,scale.y),-maxY,maxY));
            // Include exact edges as well as a 25 mm grid. Nearest valid offset
            // wins, and chosen offsets are saved rather than recomputed on load.
            var xs=new List<float>{preferred.x,-maxX,maxX};
            var ys=new List<float>{preferred.y,-maxY,maxY};
            for(int i=-9;i<=9;i++) xs.Add(i*.025f);
            for(int i=-4;i<=4;i++) ys.Add(i*.025f);
            var options=(from x in xs.Distinct() from y in ys.Distinct()
                         let v=new Vector2(x,y)
                         orderby (v-preferred).sqrMagnitude
                         select v);
            foreach(var offset in options)
            {
                var candidate=new Placement(requested.Side,requested.Turn){HasRearOffset=true,RearOffset=offset};
                if(Clear(item,candidate)){result=candidate;return true;}
            }
            // Keep the default ghost and its blocker when no valid pose exists.
            Clear(item,requested);
            return false;
        }
        // The native VR snappable path can still mount; it previews a default
        // orientation while close to the target. Mouse-wheel cycling is PC only.
        public override void HoverVR(SnappableItem item,bool hovering)
        {
            if(hovering && AcceptsRadio(item))
            {
                RadioPlacement.MarkHover(this,item,false);
            }
            else if(RadioPlacement.IsTarget(this,item)) RadioPlacement.End();
        }
        private void LateUpdate()
        {
            if(VRManager.IsVREnabled()) RadioPlacement.DrawVR(this);
        }
        private void OnDestroy()
        {
            RadioPlacement.Unregister(this);
            if(gadgetBase) gadgetBase.ForceRemoveCalled-=OnMountRemoval;
        }
        internal void OnMountRemoval(GadgetBase gadget, bool force)
        {
            if (SnappedItem) UnsnapItem(true);
        }
    }

    internal struct Placement
    {
        internal Position Side;
        internal int Turn;
        internal bool HasRearOffset;
        internal Vector2 RearOffset;
        internal Placement(Position side,int turn){Side=side;Turn=turn;HasRearOffset=false;RearOffset=Vector2.zero;}
    }

    // Scope selection and scroll capture to a single held radio and mount, just
    // as GadgetItem.GadgetPlacingContext scopes its native attachment positions.
    internal static class RadioPlacement
    {
        private static readonly List<RadioPoint> Points=new List<RadioPoint>();
        private static RadioPoint target;
        private static SnappableItem radio;
        private static List<Placement> choices;
        private static int index;
        private static Placement resolved;
        private static bool hasResolved;
        private static float retryAt;
        private static int seen=-100;
        private static MouseInputEvents scrollSource;
        internal static bool TargetsEnabled;

        internal static void Register(RadioPoint point)
        {
            Points.Add(point);
            point.TargetCollider.enabled=TargetsEnabled || VRManager.IsVREnabled();
        }
        internal static void Unregister(RadioPoint point)
        {
            Points.Remove(point);
            if(target==point) End();
        }
        internal static void SetTargets(bool active)
        {
            if(TargetsEnabled==active) return;
            TargetsEnabled=active;
            for(int i=Points.Count-1;i>=0;i--)
            {
                var p=Points[i];
                if(!p){Points.RemoveAt(i);continue;}
                if(p.TargetCollider) p.TargetCollider.enabled=active;
            }
        }
        internal static bool IsTarget(RadioPoint point,SnappableItem item)
        {
            return target==point && radio==item;
        }
        internal static Placement GetSelection(RadioPoint point,SnappableItem item)
        {
            if(!IsTarget(point,item) || choices==null || choices.Count==0)
            {
                End();
                target=point;radio=item;
                choices=new List<Placement>();
                int mask=Main.Mask(point.gadgetBase);
                // First scroll to a different mounting side; then alternate rotations.
                for(int turn=0;turn<4;turn++)
                    for(int side=0;side<3;side++)
                        if((mask&(1<<side))!=0) choices.Add(new Placement((Position)side,turn));
                index=0;
                // As on native gadgets, start with the most upright fitting pose.
                float best=float.NegativeInfinity;
                for(int i=0;i<choices.Count;i++)
                {
                    var rot=point.Pose(item.Item,choices[i]).Item2;
                    float score=Vector3.Dot(rot*Vector3.up,Vector3.up)*4f+
                        Vector3.Dot(rot*Vector3.forward,item.Item.transform.forward);
                    if(score>best){best=score;index=i;}
                }
            }
            return choices.Count>0?choices[index]:new Placement(Position.Rear,0);
        }
        internal static Placement GetAttachSelection(RadioPoint p,SnappableItem item)
        {
            var selected=GetSelection(p,item);
            return hasResolved && resolved.Side==selected.Side && resolved.Turn==selected.Turn?resolved:selected;
        }
        internal static void MarkHover(RadioPoint p,SnappableItem item,bool mouse)
        {
            GetSelection(p,item);
            seen=Time.frameCount;
            if(mouse && !scrollSource)
            {
                scrollSource=MouseInputEvents.Instance;
                if(scrollSource) scrollSource.SubscribeScrollReceiver(Scroll,1);
            }
        }
        private static void Scroll(int value)
        {
            if(!target || !radio || !radio.Item || !radio.Item.IsGrabbed() || choices==null ||
               choices.Count<2 || value==0 || Time.frameCount-seen>1) return;
            if(DV.AppUtil.Instance && DV.AppUtil.Instance.IsTimePaused) return;
            // Native GadgetItem uses scroll up = previous, down = next.
            int delta=value>0?-1:1;
            index=(index+delta+choices.Count)%choices.Count; hasResolved=false; retryAt=0;
        }
        internal static void Preview(RadioPoint p,SnappableItem item,bool mouse)
        {
            MarkHover(p,item,mouse);
            Placement requested=GetSelection(p,item);
            Placement selected=GetAttachSelection(p,item);
            bool ready=p.MountReady(item,false);
            bool valid=ready && p.Clear(item.Item,selected);
            if(valid){resolved=selected;hasResolved=true;}
            else if(ready && Time.unscaledTime>=retryAt)
            {
                retryAt=Time.unscaledTime+1f;
                valid=p.TryFindClearRear(item.Item,requested,out selected);
                resolved=selected;hasResolved=true;
            }
            var pose=p.Pose(item.Item,selected);
            if(item.HighlightMeshes!=null)
                GadgetSystemUtility.DrawHighlight(pose.Item1,pose.Item2,item.HighlightMeshes,
                    valid?GadgetSystemUtility.COLOR_HIGHLIGHT_GOOD:GadgetSystemUtility.COLOR_HIGHLIGHT_BAD);
            if(mouse && InteractionTextControllerNonVr.Instance)
                InteractionTextControllerNonVr.Instance.DisplayText(
                    (valid?"Mount radio: ":ready?"Obstructed: ":"Mount unavailable: ")+selected.Side+" ("+(selected.Turn*90)+" deg)"+(!valid && ready && !string.IsNullOrEmpty(p.Blocker)?" ["+p.Blocker.Substring(0,Math.Min(42,p.Blocker.Length))+"]":"")+" | Scroll to change");
        }
        internal static void DrawVR(RadioPoint p)
        {
            if(target!=p || !radio || !radio.Item || !radio.Item.IsGrabbed()) return;
            Preview(p,radio,false);
        }
        internal static void EndIfNotHovered()
        {
            if(!target || !radio || !radio.Item || !radio.Item.IsGrabbed() || seen!=Time.frameCount) End();
        }
        internal static void End()
        {
            if(scrollSource) scrollSource.UnsubscribeScrollReceiver(Scroll);
            scrollSource=null; target=null; radio=null; choices=null; index=0; seen=-100; hasResolved=false; retryAt=0;
        }
    }

    // Native pointer handling sets up targets before the game's raycast and
    // automatically ends the session when the crosshair leaves the mount.
    [HarmonyPatch(typeof(InsertItemIntoTargetHandler), "Update")]
    static class HoverLifetime
    {
        static void Prefix(Grabber ___grabber)
        {
            if(VRManager.IsVREnabled()) return;
            var held=___grabber ? ___grabber.CurrentItemHeld : null;
            var item=held ? held.GetComponent<ItemBase>() : null;
            bool active=Main.IsRadio(item);
            if(active) CustomizationPlacementMeshes.EnsurePlacingMeshesAreActive();
            RadioPlacement.SetTargets(active);
        }
        static void Postfix()
        {
            if(!VRManager.IsVREnabled()) RadioPlacement.EndIfNotHovered();
        }
    }
    [HarmonyPatch(typeof(SnappableItem), "IsHoverCompatible")]
    static class RadioHoverCompatibility
    {
        static bool Prefix(SnappableItem __instance,ItemUseTarget __0, ref bool __result)
        {
            var p=__0?__0.GetComponent<RadioPoint>():null;
            if(!p || !Main.IsRadio(__instance.Item)) return true;
            // Red preview even if the mount is occupied, unsecured or obstructed.
            __result=p.AcceptsRadio(__instance);
            return false;
        }
    }
    [HarmonyPatch(typeof(SnappableItem), "HandleHover")]
    static class RadioHover
    {
        static bool Prefix(SnappableItem __instance,ItemUseTarget __0,ref bool __result)
        {
            var p=__0?__0.GetComponent<RadioPoint>():null;
            if(!p || !Main.IsRadio(__instance.Item)) return true;
            if(p.AcceptsRadio(__instance)) RadioPlacement.Preview(p,__instance,true);
            __result=true;
            return false;
        }
    }
    [HarmonyPatch(typeof(Mount), "get_IsInUse")]
    static class ProtectOccupiedMount
    {
        static void Postfix(Mount __instance,ref bool __result)
        {
            if(__result) return;
            var p=__instance.GetComponentInChildren<RadioPoint>(true);
            if(p && p.SnappedItem) __result=true;
        }
    }

    [HarmonyPatch(typeof(Mount), "Awake")]
    static class AddPoint
    {
        static void Postfix(Mount __instance)
        {
            try { Main.Ensure(__instance); }
            catch(Exception e) { Main.Log.Error("Mount setup: " + e); }
        }
    }
    [HarmonyPatch(typeof(Mount), "Accepts")]
    static class PreventDoubleMount
    {
        static void Postfix(Mount __instance, ref bool __result)
        {
            if (!__result) return;
            var p = __instance.GetComponentInChildren<RadioPoint>(true);
            if (p && p.SnappedItem) __result = false;
        }
    }
    [HarmonyPatch(typeof(ItemSnapPointBase), "CalculateWorldEndPose")]
    static class RadioPose
    {
        static bool Prefix(ItemSnapPointBase __instance, ItemBase __0, ref ValueTuple<Vector3,Quaternion> __result)
        {
            RadioPoint p = __instance as RadioPoint;
            if (!p || !Main.IsRadio(__0)) return true;
            __result = p.Pose(__0);
            return false;
        }
    }
    [HarmonyPatch(typeof(ItemSaveData), "SaveItemData")]
    static class SaveRadio
    {
        static void Postfix(ItemSaveData __instance, JObject __result)
        {
            if (__result == null) return;
            var item = __instance.GetComponent<ItemBase>();
            if (!Main.IsRadio(item)) return;
            var p = item.SnappableItem ? item.SnappableItem.SnappedTo as RadioPoint : null;
            if (!p || !p.gadgetBase || !p.gadgetBase.Custom) { __result.Remove(Main.SaveKey); return; }
            __result[Main.SaveKey] = new JObject {
                ["car"] = p.gadgetBase.Custom.GetIdentificationKey(),
                ["uid"] = p.gadgetBase.UID,
                ["side"] = (int)p.Side,
                ["turn"] = p.Turn,
                ["offset"] = p.HasRearOffset ? new JArray(p.RearOffset.x,p.RearOffset.y) : null
            };
            // Native save uses these for Hanger, but demands GadgetWithSnapPoint on load.
            __result.Remove("SnappedOnHangerCarID");
            __result.Remove("SnappedOnHangerUIDKey");
        }
    }
    [HarmonyPatch(typeof(ItemSaveData), "LoadItemData")]
    static class LoadRadio
    {
        static void Postfix(ItemSaveData __instance, JObject __0)
        {
            var item = __instance.GetComponent<ItemBase>();
            if (!Main.IsRadio(item) || __0 == null) return;
            var data = __0[Main.SaveKey] as JObject;
            if (data == null) return;
            try {
                Customization custom;
                TrainCarCustomization.TrainCarCustomizerBase gadget;
                int side = (int)data["side"], turn = (int)data["turn"];
                if (side < 0 || side > 2 || turn < 0 || turn > 3) return;
                if (!Customization.TryGetFromIdentificationKey((string)data["car"],out custom) ||
                    !custom.TryGetCustomizerByUID((int)data["uid"],out gadget))
                { Main.Log.Warning("Saved radio mount was not found; leaving radio loose."); return; }
                var p = Main.Ensure(gadget.GetComponent<Mount>());
                if (!p || !item.SnappableItem || item.SnappableItem.IsSnapped) return;
                p.Side=(Position)side; p.Turn=turn; p.Restoring=true;
                var offset=data["offset"] as JArray;
                p.HasRearOffset=offset!=null && offset.Count==2;
                p.RearOffset=p.HasRearOffset?new Vector2(Mathf.Clamp((float)offset[0],-.247f,.247f),Mathf.Clamp((float)offset[1],-.123f,.123f)):Vector2.zero;
                try {
                    if (item.ItemRigidbody.isKinematic) item.ItemRigidbody.isKinematic=false;
                    if (!p.SnapItem(item,true)) Main.Log.Warning("Saved radio mount could not be restored.");
                } finally { p.Restoring=false; }
            } catch(Exception e) { Main.Log.Error("Radio mount restore: "+e); }
        }
    }
}








