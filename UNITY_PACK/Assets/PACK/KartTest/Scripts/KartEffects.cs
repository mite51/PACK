using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>Presentation consumes completed simulation samples; it never writes controller state.</summary>
    public sealed class KartEffects : MonoBehaviour
    {
        public float BoostIntensity { get; private set; }
        public KartBodyState Body { get; private set; }
        private ParticleSystem _flame, _smoke, _sparks;
        private Material _material;
        private readonly TrailRenderer[] _skids = new TrailRenderer[2];
        private float _emissionTime;

        private void Awake()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            _material = new Material(shader);
            _flame = MakeParticles("Boost exhaust", 256);
            _smoke = MakeParticles("Tire smoke", 512);
            _sparks = MakeParticles("Drift sparks", 512);
            for (int i = 0; i < _skids.Length; i++)
            {
                var skid = new GameObject("Rear skid " + i); skid.transform.SetParent(transform, false);
                _skids[i] = skid.AddComponent<TrailRenderer>();
                _skids[i].sharedMaterial = _material; _skids[i].time = 5;
                _skids[i].startWidth = _skids[i].endWidth = .16f;
                _skids[i].startColor = new Color(.035f, .035f, .035f, .6f);
                _skids[i].endColor = new Color(.035f, .035f, .035f, 0);
                _skids[i].minVertexDistance = .15f; _skids[i].emitting = false;
            }
        }
        private ParticleSystem MakeParticles(string label, int capacity)
        {
            var child = new GameObject(label); child.transform.SetParent(transform, false);
            var particles = child.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity; main.startSpeed = 0; main.startLifetime = .3f;
            var emission = particles.emission; emission.enabled = false;
            var shape = particles.shape; shape.enabled = false;
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = _material;
            particles.useAutoRandomSeed = false; particles.randomSeed = 17;
            return particles;
        }
        public void Clear()
        {
            BoostIntensity = 0; _emissionTime = 0;
            _flame.Clear(); _smoke.Clear(); _sparks.Clear();
            foreach (var skid in _skids) { skid.emitting = false; skid.Clear(); }
        }
        public void Sample(KartOutput output, KartBodyState body, float charge, float dt)
        {
            Body = body;
            for (int i = 0; i < _skids.Length; i++)
            {
                // Flat-track presentation approximation; native contacts still own the actual physics.
                Vector3 mark = body.Position - body.Forward * 1.079746f + body.Right * (i == 0 ? -.809f : .809f);
                mark.y = .012f;
                _skids[i].transform.position = mark;
                _skids[i].emitting = output.Grounded && body.Speed > 12 && Mathf.Abs(body.Slip) > 8;
            }
            BoostIntensity = Mathf.MoveTowards(BoostIntensity, output.Boosting ? 1 : 0, dt * 5);
            if (!output.Boosting) _flame.Clear();
            _emissionTime += dt;
            if (_emissionTime >= 1f / 60)
            {
                _emissionTime %= 1f / 60;
                Vector3 rear = body.Position - body.Forward * 1.15f - body.Up * .15f;
                if (output.Boosting)
                    Emit(_flame, rear, body.Velocity - body.Forward * 6, new Color(1, .35f, .02f), .32f, .13f, 4);
                if (output.Grounded && body.Speed > 12 && Mathf.Abs(body.Slip) > 8)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 contact = rear + body.Right * (.8f * side) - body.Up * .85f;
                        Emit(_smoke, contact, Vector3.up * .8f, new Color(.6f, .6f, .6f, .35f), .35f, .6f, 1);
                        if (charge > .2f)
                            Emit(_sparks, contact, body.Velocity * .15f + Vector3.up * 1.5f,
                                charge >= .65f ? Color.cyan : Color.yellow, .08f, .25f, 2);
                    }
            }
            // Particle lifetimes follow simulation time, including pauses and slow frames.
            _flame.Simulate(dt, false, false); _smoke.Simulate(dt, false, false); _sparks.Simulate(dt, false, false);
        }
        private static void Emit(ParticleSystem particles, Vector3 position, Vector3 velocity, Color color, float size, float life, int count)
        {
            particles.Emit(new ParticleSystem.EmitParams { position = position, velocity = velocity,
                startColor = color, startSize = size, startLifetime = life }, count);
        }
        private void OnGUI()
        {
            if (BoostIntensity <= .01f || GetComponent<KartTestController>()?.enabled != true) return;
            Color old = GUI.color; GUI.color = new Color(.2f, .8f, 1, BoostIntensity * .45f);
            for (int i = 0; i < 9; i++)
            {
                float y = Screen.height * (i + .5f) / 9;
                GUI.DrawTexture(new Rect(0, y, 35 + i % 3 * 18, 2), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - 60, y + 12, 60, 2), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }
        private void OnDestroy() { if (_material != null) Destroy(_material); }
    }
}
