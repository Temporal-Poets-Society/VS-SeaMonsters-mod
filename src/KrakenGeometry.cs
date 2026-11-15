using System;
using Hansa;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

public static class KrakenGeometry
{
    public static readonly double[] ArmLengths = [5, 4.5, 4, 3.5, 3];
    public static readonly double[] ArmWidths = [2.2, 1.8, 1.35, 0.95, 0.55];
    // Mirrors TIP in tools/generate-kraken.py; a test compares them with the model.
    public static readonly double[] TipSpans = [1, .9, .8, .7], TipCurls = [10, 30, 34, 38];

    // Swept ball vs two mantle ellipsoids and arm capsules with their coiled tips. Includes long arms outside the
    // engine's small creature query. The second ellipsoid covers the mantle swept back and up over the head.
    // The target ship defaults to the one the Kraken holds.
    public static double FirstHit(EntityKraken entity, Vec3d a, Vec3d segment, double hitRadius = 0, EntityShip ship = null)
    {
        var start = Local(entity, a);
        var end = Local(entity, a.AddCopy(segment));
        var ray = end.SubCopy(start);
        hitRadius = Math.Max(0, hitRadius);
        double best = Math.Min(
            Ellipsoid(start, ray, new Vec3d(0, 3.5, 0), new Vec3d(5.8 + hitRadius, 4.5 + hitRadius, 5.8 + hitRadius)),
            Ellipsoid(start, ray, new Vec3d(0, 7, -1.6), new Vec3d(4.8 + hitRadius, 3.4 + hitRadius, 4.6 + hitRadius)));
        for (int arm = 0; arm < 8; arm++)
        {
            if(entity.GripTurn>.001)
            {
                ship??=entity.World?.GetEntityById(entity.TargetId) as EntityShip;
                var points=KrakenGrip.ArmPoints(entity,ship,arm,entity.GripTurn,entity.GripClosure,entity.SwimClock);
                for(int i=0;i<5;i++) Capsule(Local(entity,points[i]),Local(entity,points[i+1]),KrakenGrip.ArmRadius(i)+hitRadius);
                var frame=KrakenRig.Frame(entity,ship,points,4,entity.GripClosure);
                var coil=KrakenGrip.Coil(KrakenGrip.WorldToModel(entity,points[5]),frame.Forward.Mul(frame.Length/ArmLengths[4]),
                    frame.Right.Mul(KrakenGrip.CoilSide(arm)));
                var tipFrom=Local(entity,points[5]);
                foreach(var p in coil)
                {
                    var tipTo=Local(entity,KrakenGrip.ModelToWorld(entity,p));
                    Capsule(tipFrom,tipTo,KrakenGrip.ArmRadius(4)+hitRadius); tipFrom=tipTo;
                }
                continue;
            }
            double angle = arm * Math.PI / 4;
            var joint = new Vec3d(Math.Sin(angle) * 4.5, 0, Math.Cos(angle) * 4.5);
            double bend = 0;
            for (int i = 0; i < ArmLengths.Length; i++)
            {
                bend += Bend(entity.Brain.Phase, arm, i, entity.Brain.PhaseSeconds) * Math.PI / 180;
                var next = joint.AddCopy(Math.Sin(angle) * Math.Cos(bend) * ArmLengths[i], -Math.Sin(bend) * ArmLengths[i], Math.Cos(angle) * Math.Cos(bend) * ArmLengths[i]);
                // Several spheres form each tapered segment; small overlap avoids gaps during fast ball flight.
                int count = (int)Math.Ceiling(ArmLengths[i] / 0.7);
                for (int j = 0; j <= count; j++)
                {
                    var center = joint.AddCopy((next.X - joint.X) * j / count, (next.Y - joint.Y) * j / count, (next.Z - joint.Z) * j / count);
                    double r = ArmWidths[i] * 0.55 + 0.15 + hitRadius;
                    double hit = Ellipsoid(start, ray, center, new Vec3d(r, r, r));
                    best = Math.Min(best, hit);
                }
                joint = next;
            }
            var along = new Vec3d(Math.Sin(angle) * Math.Cos(bend), -Math.Sin(bend), Math.Cos(angle) * Math.Cos(bend));
            var aside = new Vec3d(Math.Cos(angle), 0, -Math.Sin(angle)).Mul(KrakenGrip.CoilSide(arm));
            var tip = joint;
            foreach (var p in KrakenGrip.Coil(joint, along, aside))
            {
                Capsule(tip, p, ArmWidths[4] * 0.55 + 0.15 + hitRadius);
                tip = p;
            }
        }
        return best;

        void Capsule(Vec3d from, Vec3d to, double r)
        {
            int count = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(to) / .5));
            for (int j = 0; j <= count; j++)
            {
                var center = from.AddCopy((to.X - from.X) * j / count, (to.Y - from.Y) * j / count, (to.Z - from.Z) * j / count);
                best = Math.Min(best, Ellipsoid(start, ray, center, new Vec3d(r, r, r)));
            }
        }
    }

    public static double Bend(KrakenPhase phase, int arm, int joint, double seconds)
    {
        bool grab = phase == KrakenPhase.Grab;
        bool reach = phase is KrakenPhase.Approach or KrakenPhase.Windup;
        double speed = phase switch { KrakenPhase.Grab => .6, KrakenPhase.Circle or KrakenPhase.Recover or KrakenPhase.Approach or KrakenPhase.Windup => .8,
            KrakenPhase.Flee => 1.5, _ => .65 };
        double frame = seconds * 30 * speed % 120;
        int key = (int)(frame / 20);
        double weight = (frame - key * 20) / 20;
        double wave = Math.Sin(key * Math.PI / 3 + arm * .65 - joint * .85) * (1 - weight)
            + Math.Sin(((key + 1) % 6) * Math.PI / 3 + arm * .65 - joint * .85) * weight;
        return (grab ? -24 : reach ? -13 : joint >= 3 ? 13 : 3) + wave * (grab ? 4 : phase == KrakenPhase.Flee ? 17 : 10);
    }

    static Vec3d Local(EntityKraken entity, Vec3d p)
    {
        var local=KrakenGrip.WorldToModel(entity,p);
        double turn=KrakenGrip.Angle(entity.GripTurn);
        return new Vec3d(local.X, Math.Cos(turn)*local.Y+Math.Sin(turn)*local.Z, -Math.Sin(turn)*local.Y+Math.Cos(turn)*local.Z);
    }

    public static double Ellipsoid(Vec3d origin, Vec3d segment, Vec3d center, Vec3d radius)
    {
        double x = (origin.X - center.X) / radius.X, y = (origin.Y - center.Y) / radius.Y, z = (origin.Z - center.Z) / radius.Z;
        double dx = segment.X / radius.X, dy = segment.Y / radius.Y, dz = segment.Z / radius.Z;
        double c = x * x + y * y + z * z - 1;
        if (c <= 0) return 0;
        double aa = dx * dx + dy * dy + dz * dz;
        if (aa < 1e-12) return double.MaxValue;
        double b = 2 * (x * dx + y * dy + z * dz), discr = b * b - 4 * aa * c;
        if (discr < 0) return double.MaxValue;
        double t = (-b - Math.Sqrt(discr)) / (2 * aa);
        return t >= 0 && t <= 1 ? t : double.MaxValue;
    }
}
