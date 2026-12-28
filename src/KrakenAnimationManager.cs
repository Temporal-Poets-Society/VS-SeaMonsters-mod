using System;
using Hansa;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

public sealed class KrakenAnimationManager(EntityKraken kraken) : AnimationManager(kraken)
{
    double turn,closure,clock;
    bool initialized;
    public override void OnClientFrame(float dt)
    {
        base.OnClientFrame(dt);
        if(Animator?.Matrices==null || !kraken.IsRendered && !kraken.IsShadowRendered) return;
        if(!initialized) { turn=kraken.GripTurn; closure=kraken.GripClosure; initialized=true; }
        turn+=Math.Clamp(kraken.GripTurn-turn,-dt,dt);
        closure+=Math.Clamp(kraken.GripClosure-closure,-dt*2,dt*2);
        clock+=dt;
        if(turn>.001) KrakenRig.Apply(kraken,Animator,kraken.World.GetEntityById(kraken.TargetId) as EntityShip,turn,closure,clock);
    }
}

public static class KrakenRig
{
    public static void Apply(EntityKraken kraken,IAnimator animator,EntityShip ship,double turn,double closure,double clock)
    {
        var root=animator.GetPosebyName("root")?.ForElement;
        if(root==null || animator.Matrices==null) return;
        var matrices=animator.Matrices;
        var offset=ship==null ? new Vec3d()
            : KrakenGrip.PushOut(kraken,ship,kraken.Pos.XYZ,KrakenGrip.Anchor(ship,turn,kraken.GripSide),turn).SubCopy(kraken.Pos.XYZ);
        var modelOffset=KrakenGrip.WorldToModel(kraken,kraken.Pos.XYZ.AddCopy(offset));
        var previous=new float[16]; Array.Copy(matrices,root.JointId*16,previous,0,16);
        var body=Mat4f.Create(); Mat4f.Translate(body,body,.5f+(float)modelOffset.X,(float)modelOffset.Y,.5f+(float)modelOffset.Z);
        Mat4f.RotateX(body,body,(float)KrakenGrip.Angle(turn)); Mat4f.Translate(body,body,-.5f,0,-.5f);
        Array.Copy(body,0,matrices,root.JointId*16,16);
        var undo=Mat4f.Create(); Mat4f.Invert(undo,previous);
        foreach(string name in new[]{"beak-upper","beak-lower"})
        {
            var e=animator.GetPosebyName(name)?.ForElement; if(e==null) continue;
            var original=new float[16]; Array.Copy(matrices,e.JointId*16,original,0,16);
            var corrected=Mat4f.Create(); Mat4f.Mul(corrected,undo,original); Mat4f.Mul(corrected,body,corrected);
            Array.Copy(corrected,0,matrices,e.JointId*16,16);
        }
        for(int arm=0;arm<8;arm++)
        {
            var points=KrakenGrip.ArmPoints(kraken,ship,arm,turn,closure,clock,offset);
            for(int joint=0;joint<5;joint++)
            {
                var e=animator.GetPosebyName($"arm{arm}-joint{joint}")?.ForElement;
                if(e==null) continue;
                var (start,forward,right,up,length)=Frame(kraken,ship,points,joint,closure);
                if(length<.001) continue;
                var desired=Mat4f.Create();
                desired[0]=(float)right.X; desired[1]=(float)right.Y; desired[2]=(float)right.Z;
                desired[4]=(float)up.X; desired[5]=(float)up.Y; desired[6]=(float)up.Z;
                double stretch=length/KrakenGeometry.ArmLengths[joint];
                desired[8]=(float)(forward.X*stretch); desired[9]=(float)(forward.Y*stretch); desired[10]=(float)(forward.Z*stretch);
                desired[12]=(float)(start.X+.5); desired[13]=(float)start.Y; desired[14]=(float)(start.Z+.5);
                float half=(float)KrakenGeometry.ArmWidths[joint]/2;
                Mat4f.Translate(desired,desired,-half,-half,0);
                var skin=Mat4f.Create(); Mat4f.Mul(skin,desired,e.inverseModelTransform??e.GetInverseModelMatrix());
                Array.Copy(skin,0,matrices,e.JointId*16,16);
            }
        }
    }

    public static (Vec3d Start,Vec3d Forward,Vec3d Right,Vec3d Up,double Length) Frame(EntityKraken kraken,EntityShip ship,Vec3d[] points,int joint,double closure)
    {
        var start=KrakenGrip.WorldToModel(kraken,points[joint]);
        var end=KrakenGrip.WorldToModel(kraken,points[joint+1]);
        var forward=end.SubCopy(start); double length=forward.Length(); if(length<.001) return (start,forward,forward,forward,length); forward.Mul(1/length);
        var right=new Vec3d(1,0,0);
        if(Math.Abs(forward.X)>.95) right.Set(0,0,1);
        right=right.SubCopy(forward.Clone().Mul(right.Dot(forward))).Normalize();
        var up=forward.Cross(right).Normalize();
        if(ship?.Def!=null && closure>0)
        {
            var l=ship.WorldToLocal(points[joint].X,points[joint].Y,points[joint].Z);
            ship.LocalToWorld(l.X,Math.Clamp(l.Y,KrakenGrip.Keel(ship.Def),ship.Def.DeckY),
                Math.Clamp(l.Z,-ship.Def.Beam/2,ship.Def.Beam/2),out double hx,out double hy,out double hz);
            var away=start.SubCopy(KrakenGrip.WorldToModel(kraken,new Vec3d(hx,hy,hz)));
            away=away.SubCopy(forward.Clone().Mul(away.Dot(forward)));
            if(away.Length()>.01) { up=away.Normalize(); right=up.Cross(forward).Normalize(); }
        }
        return (start,forward,right,up,length);
    }
}
