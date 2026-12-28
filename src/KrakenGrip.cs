using System;
using System.Collections.Generic;
using Hansa;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

// One geometry model shared by movement, tentacle posing, cannon hits and regression tests.
public static class KrakenGrip
{
    public const double BodyRadius = 6.7, BodyHeight = 10.7, BodyDepth = 2.4, KeelClearance = 2.3;
    public static double Keel(ShipDefinition def) => Math.Min(def.KeelY,def.Grid?.OY??def.KeelY);
    public static double HalfWidth(ShipDefinition def) => Math.Max(def.Beam/2,Math.Max(-def.Grid.OZ,def.Grid.MaxZ));
    public static double Angle(double turn) => turn*Math.PI/2;
    public static float Facing(EntityShip ship,int side) => ship.Pos.Yaw+(side<0?0:(float)Math.PI);
    // Native EntityShapeRenderer.loadModelMatrix adds 90 degrees to entity yaw.
    // Collision, arm skinning and cannon geometry must use that same outer frame.
    public static double ModelYaw(EntityKraken kraken) => kraken.Pos.Yaw+Math.PI/2;
    public static bool Attacking(KrakenPhase phase) => phase is KrakenPhase.Approach or KrakenPhase.Windup or KrakenPhase.Grab;
    public static double BodyTop(double turn)
    {
        double angle = Angle(turn);
        return Math.Max(BodyHeight * Math.Cos(angle), -BodyDepth * Math.Cos(angle)) + BodyRadius * Math.Abs(Math.Sin(angle));
    }
    public static Vec3d Anchor(EntityShip ship, double turn = 1, int side = 1)
    {
        // Rotate the underside toward the broadside, leaving the mantle at cannon height.
        double angle=Angle(turn);
        double clearance=BodyDepth*Math.Sin(angle)+BodyRadius*Math.Cos(angle)+.8
            +BodyHeight*(Math.Abs(Math.Sin(ship.Roll))+Math.Abs(Math.Sin(ship.Pitch)));
        ship.LocalToWorld(ship.Def.WaterClip?.WaterlineCentre ?? 0, ship.Def.Waterline,
            side*(HalfWidth(ship.Def)+clearance), out double x, out double y, out double z);
        return new Vec3d(x,y,z);
    }
    // Where to steer for the grip: past the end of the hull first, then along her side. Straight at the grip from right
    // ahead or astern, the end of the hull lay across every heading and held the Kraken there (SM-0006).
    public static Vec3d Course(EntityShip ship, Vec3d position, int side)
    {
        var grip=Anchor(ship,1,side); var goal=ship.WorldToLocal(grip.X,grip.Y,grip.Z); var here=ship.WorldToLocal(position.X,position.Y,position.Z);
        var grid=ship.Grid??ship.Def.Grid; double reach=BodyRadius*Math.Sqrt(2);
        bool beyond=here.X>grid.MaxX || here.X<grid.OX;
        if(!beyond || here.Z*side>=goal.Z*side-.5) return grip;
        ship.LocalToWorld(Math.Clamp(here.X,grid.OX-reach,grid.MaxX+reach),goal.Y,goal.Z,out double x,out double y,out double z);
        return new Vec3d(x,y,z);
    }
    // How far from a ship's origin the body box can still meet its grid. BodyBlocked boxes the body's corners,
    // which lie within BodyRadius·√2 of its centre on each horizontal axis at any yaw; 2 more for roll and pitch.
    public static double Clearance(EntityShip ship)
    {
        var grid=ship.Grid??ship.Def.Grid;
        double reach=BodyRadius*Math.Sqrt(2);
        return Math.Sqrt(Math.Pow(Math.Max(-grid.OX,grid.MaxX)+reach,2)+Math.Pow(Math.Max(-grid.OZ,grid.MaxZ)+reach,2))+2;
    }
    // The warning circle round the target: wide enough to pass outside every other ship lying across it.
    // A second ship on the circle used to block every heading the Kraken tried, so it stopped there for good.
    public static double CircleRadius(EntityShip target, IEnumerable<EntityShip> ships)
    {
        double radius=Math.Max(target.Def.Length/2+18,38);
        if(ships==null) return radius;
        for(int pass=0;pass<4;pass++)
        {
            double before=radius;
            foreach(var ship in ships)
            {
                if(ship==target || ship?.Def?.Grid==null || !ship.Alive || ship.GoneDown || ship.Pos.Dimension!=target.Pos.Dimension) continue;
                double distance=Math.Sqrt(Math.Pow(ship.Pos.X-target.Pos.X,2)+Math.Pow(ship.Pos.Z-target.Pos.Z,2)), clearance=Clearance(ship);
                if(Math.Abs(distance-radius)<clearance) radius=distance+clearance;
            }
            if(radius==before) break;
        }
        return radius;
    }
    public static double ArmRadius(int joint) => KrakenGeometry.ArmWidths[joint] * .8 + .22;
    public static double PreferredLane(EntityShip ship,int arm,int side)
    {
        // Preserve anatomical order and reserve a separate longitudinal sector for
        // each arm. Obstacle avoidance may not move an arm into its neighbour's gap.
        int slot=arm switch { 5 or 6=>0,4 or 7=>1,3 or 0=>2,_=>3 };
        if(side<0) slot=3-slot;
        double middle=ship.Def.WaterClip?.WaterlineCentre??0;
        double span=Math.Max(0,Math.Min(6.75,Math.Min(middle-ship.Def.Grid.OX-2,ship.Def.Grid.MaxX-2-middle)));
        return middle+(slot-1.5)*span/1.5;
    }

    public static Vec3d ModelToWorld(EntityKraken kraken, Vec3d point)
    {
        double a = ModelYaw(kraken), c = Math.Cos(a), s = Math.Sin(a);
        return new Vec3d(kraken.Pos.X + c*point.X + s*point.Z, kraken.Pos.Y + point.Y, kraken.Pos.Z - s*point.X + c*point.Z);
    }
    public static Vec3d WorldToModel(EntityKraken kraken, Vec3d point)
    {
        double a = ModelYaw(kraken), c = Math.Cos(a), s = Math.Sin(a);
        double x = point.X-kraken.Pos.X, z = point.Z-kraken.Pos.Z;
        return new Vec3d(c*x-s*z, point.Y-kraken.Pos.Y, s*x+c*z);
    }
    public static Vec3d BodyPoint(EntityKraken kraken, Vec3d point, double turn)
    {
        double a = Angle(turn);
        return ModelToWorld(kraken, new Vec3d(point.X, point.Y*Math.Cos(a)-point.Z*Math.Sin(a), point.Y*Math.Sin(a)+point.Z*Math.Cos(a)));
    }

    // All eight corners give a conservative body box in the ship's moving frame.
    // Check the actual solid grid AND the enclosed hold, so a hollow hull cannot swallow the mantle.
    public static bool BodyBlocked(EntityKraken kraken, EntityShip ship, Vec3d position, double turn)
    {
        if (ship?.Def?.Grid == null || !ship.Alive || ship.GoneDown || ship.Pos.Dimension != kraken.Pos.Dimension) return false;
        if (Math.Pow(position.X-ship.Pos.X,2)+Math.Pow(position.Z-ship.Pos.Z,2) > Math.Pow(ship.Def.Length+20,2)) return false;
        double x0=double.MaxValue,y0=x0,z0=x0,x1=double.MinValue,y1=x1,z1=x1;
        var delta=position.SubCopy(kraken.Pos.XYZ);
        foreach(double x in new[]{-BodyRadius,BodyRadius})
        foreach(double y in new[]{-BodyDepth,BodyHeight})
        foreach(double z in new[]{-BodyRadius,BodyRadius})
        {
            var p=BodyPoint(kraken,new Vec3d(x,y,z),turn).Add(delta);
            var l=ship.WorldToLocal(p.X,p.Y,p.Z);
            x0=Math.Min(x0,l.X); y0=Math.Min(y0,l.Y); z0=Math.Min(z0,l.Z);
            x1=Math.Max(x1,l.X); y1=Math.Max(y1,l.Y); z1=Math.Max(z1,l.Z);
        }
        var grid=ship.Grid??ship.Def.Grid;
        return grid.Collides(x0,y0,z0,x1,y1,z1) || ship.Def.DryMask?.Collides(x0,y0,z0,x1,y1,z1)==true;
    }
    // The nearest clear point on the way from `position` toward `clear` (an anchor).
    // A marginal overlap moves the body a little instead of jumping it to the anchor,
    // which flickered between two places while the overlap came and went each frame.
    public static Vec3d PushOut(EntityKraken kraken, EntityShip ship, Vec3d position, Vec3d clear, double turn)
    {
        if(!BodyBlocked(kraken,ship,position,turn)) return position;
        Vec3d At(double f) => position.AddCopy((clear.X-position.X)*f,(clear.Y-position.Y)*f,(clear.Z-position.Z)*f);
        double lo=0,hi=1;
        for(int i=0;i<10;i++) { double mid=(lo+hi)/2; if(BodyBlocked(kraken,ship,At(mid),turn)) lo=mid; else hi=mid; }
        var pushed=At(hi);
        return BodyBlocked(kraken,ship,pushed,turn)?clear:pushed;
    }
    public static bool BodyBlocked(EntityKraken kraken, IEnumerable<EntityShip> ships, Vec3d position, double turn)
    {
        if(ships==null) return false;
        foreach(var ship in ships) if(BodyBlocked(kraken,ship,position,turn)) return true;
        return false;
    }

    // A mast stands in the middle of an arm's lane on some ships (the nao's mainmast): only then the arm steps round it, still
    // clear of its neighbours, before it settles for a grip on the near side.
    static readonly double[][] LaneOffsets={new[]{0.0,-.3,.3}}, CrossingOffsets={new[]{0.0,-.3,.3},new[]{-.6,.6,-.9,.9,-1.2,1.2,-1.5,1.5}};

    public static Vec3d[] ArmPoints(EntityKraken kraken, EntityShip ship, int arm, double turn, double closure, double clock, Vec3d offset=null)
    {
        double angle=arm*Math.PI/4;
        var start=BodyPoint(kraken,new Vec3d(Math.Sin(angle)*4.5,0,Math.Cos(angle)*4.5),turn);
        if(offset!=null) start.Add(offset);
        var points=new Vec3d[6]; points[0]=start;
        bool wrapping=ship?.Def!=null && closure>0 && turn>.99 && kraken.Pos.XYZ.DistanceTo(Anchor(ship,1,kraken.GripSide))<8;
        if(!wrapping)
        {
            // Keep the unwrapped arms on the open-water side during approach and release.
            double bend=0;
            for(int i=0;i<5;i++)
            {
                bend+=KrakenGeometry.Bend(KrakenPhase.Roam,arm,i,clock)*Math.PI/180;
                var p=new Vec3d(Math.Sin(angle)*Math.Cos(bend)*KrakenGeometry.ArmLengths[i],
                    -Math.Abs(Math.Sin(bend))*KrakenGeometry.ArmLengths[i]-.4,
                    Math.Cos(angle)*Math.Cos(bend)*KrakenGeometry.ArmLengths[i]);
                var step=ModelToWorld(kraken,p).SubCopy(kraken.Pos.XYZ);
                points[i+1]=points[i].AddCopy(step);
                if(ship?.Def!=null)
                {
                    var l=ship.WorldToLocal(points[i].X,points[i].Y,points[i].Z);
                    l.X+=Math.Sin(angle)*KrakenGeometry.ArmLengths[i]*.6;
                    l.Y+=Math.Cos(angle)*KrakenGeometry.ArmLengths[i]*.3;
                    l.Z+=kraken.GripSide*KrakenGeometry.ArmLengths[i]*.8;
                    ship.LocalToWorld(l.X,l.Y,l.Z,out double x,out double y,out double z);
                    points[i+1].Set(x,y,z);
                }
            }
            return points;
        }
        var local=ship.WorldToLocal(start.X,start.Y,start.Z);
        // Fixed groups avoid arms swapping between the upper and lower grips as
        // the ship rolls. Their roots still follow the actual body transform.
        int branch=arm>=2 && arm<=5?1:-1, side=kraken.GripSide;
        double half=HalfWidth(ship.Def);
        double edge=branch>0?ship.Def.DeckY+4:Keel(ship.Def)-KeelClearance;
        double lane=PreferredLane(ship,arm,side);
        bool foundLane=false,acrossHull=true;
        double pulse=.12*(1+Math.Sin(clock*2+arm));
        Vec3d[] Route(double x,double close)
        {
            double lift=Math.Clamp(close/.4,0,1), across=Math.Clamp((close-.4)/.4,0,1), hook=Math.Clamp((close-.8)/.2,0,1);
            double y=local.Y+(edge-local.Y)*lift, near=side*(half+2.5+pulse), far=-side*(half+1.6+pulse);
            if(!acrossHull)
                return new[]{new Vec3d(x,y,near),new Vec3d(x,y+.4*across,side*(half+2+pulse)),
                    new Vec3d(x,y+.2*across,side*(half+2.5-.9*across+pulse)),
                    new Vec3d(x,y-branch*1.3*hook,side*(half+2.5-1.3*across+pulse)),
                    new Vec3d(x,y-branch*3*hook,side*(half+2.5-1.6*across+pulse))};
            return new[]{new Vec3d(x,y,near),new Vec3d(x,y,side*(half+2+pulse)),
                new Vec3d(x,y,near*(1-across)+far*across),
                new Vec3d(x,y-branch*1.3*hook,(near+side*3)*(1-across)+(far-side*.3)*across),
                new Vec3d(x,y-branch*3*hook,(near+side*6)*(1-across)+(far-side*.6)*across)};
        }
        bool Clear(double candidate)
        {
            var preview=Route(candidate,1);
            for(int i=0;i<5;i++)
                if(LocalSegmentBlocked(ship,i==0?local:preview[i-1],preview[i],ArmRadius(i))) return false;
            return !TipBlocked(ship,Route(candidate,.4),Route(candidate,.8)) && !TipBlocked(ship,Route(candidate,.8),preview);
        }
        double preferred=lane;
        // Adapt the crossing height to current fittings within this arm's own
        // sector. Tall masts/rigging use a near-side hull grip instead of collecting
        // every arm into the same deck opening or moving the body.
        foreach(var offsets in branch>0?CrossingOffsets:LaneOffsets)
        for(int rise=0;rise<=(branch>0?4:0) && !foundLane;rise++)
        {
            edge=branch>0?ship.Def.DeckY+4+rise:Keel(ship.Def)-KeelClearance;
            foreach(double laneOffset in offsets)
                if(Clear(preferred+laneOffset)) { lane=preferred+laneOffset; foundLane=true; break; }
        }
        if(!foundLane)
        {
            acrossHull=false;
            edge=branch>0?ship.Def.DeckY+2:Keel(ship.Def)+1;
            foreach(double laneOffset in new[]{0.0,-.3,.3})
                if(Clear(preferred+laneOffset)) { lane=preferred+laneOffset; foundLane=true; break; }
        }
        if(!foundLane) return ArmPoints(kraken,ship,arm,turn,0,clock,offset);
        var route=Route(lane,closure);
        for(int i=0;i<5;i++)
        {
            ship.LocalToWorld(route[i].X,route[i].Y,route[i].Z,out double x,out double y,out double z);
            points[i+1]=new Vec3d(x,y,z);
        }
        return points;
    }

    // The coiled tip in the shape hangs off joint 4. A wrap route keeps one ship x, so the rig turns the coil
    // along ±x and stretches only its length: each coil point sweeps a straight line within a route phase.
    static bool TipBlocked(EntityShip ship, Vec3d[] from, Vec3d[] to)
    {
        foreach(double side in new[]{-1.0,1.0})
        {
            var a=Coil(from[4],Stretch(from),new Vec3d(side,0,0));
            var b=Coil(to[4],Stretch(to),new Vec3d(side,0,0));
            for(int i=0;i<a.Length;i++) if(LocalSegmentBlocked(ship,a[i],b[i],ArmRadius(4))) return true;
        }
        return false;
    }
    static Vec3d Stretch(Vec3d[] route) => route[4].SubCopy(route[3]).Mul(1/KrakenGeometry.ArmLengths[4]);

    // Coil points past the end of joint 4: along runs one unstretched block of the arm's length, aside one block of
    // its right side, toward which odd arms coil.
    public static Vec3d[] Coil(Vec3d root, Vec3d along, Vec3d aside)
    {
        var points=new Vec3d[KrakenGeometry.TipSpans.Length];
        double a=0,s=0,curl=0;
        for(int i=0;i<points.Length;i++)
        {
            curl+=KrakenGeometry.TipCurls[i]*Math.PI/180;
            a+=Math.Cos(curl)*KrakenGeometry.TipSpans[i]; s+=Math.Sin(curl)*KrakenGeometry.TipSpans[i];
            points[i]=root.AddCopy(along.X*a+aside.X*s,along.Y*a+aside.Y*s,along.Z*a+aside.Z*s);
        }
        return points;
    }
    public static int CoilSide(int arm) => arm%2==1?1:-1;

    public static bool SegmentBlocked(EntityShip ship, Vec3d a, Vec3d b, double radius)
    {
        return LocalSegmentBlocked(ship,ship.WorldToLocal(a.X,a.Y,a.Z),ship.WorldToLocal(b.X,b.Y,b.Z),radius);
    }
    static bool LocalSegmentBlocked(EntityShip ship, Vec3d a, Vec3d b, double radius)
    {
        int steps=Math.Max(1,(int)Math.Ceiling(a.DistanceTo(b)/.2));
        for(int i=0;i<=steps;i++)
        {
            var p=a.AddCopy((b.X-a.X)*i/steps,(b.Y-a.Y)*i/steps,(b.Z-a.Z)*i/steps);
            var l=p;
            var g=ship.Grid??ship.Def.Grid;
            if(g.Collides(l.X-radius,l.Y-radius,l.Z-radius,l.X+radius,l.Y+radius,l.Z+radius)
                || ship.Def.DryMask?.Collides(l.X-radius,l.Y-radius,l.Z-radius,l.X+radius,l.Y+radius,l.Z+radius)==true) return true;
        }
        return false;
    }
}
