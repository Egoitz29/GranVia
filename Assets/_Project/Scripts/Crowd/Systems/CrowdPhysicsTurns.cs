using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GranVia.Crowd
{
    /// <summary>
    /// Reparte en varios fotogramas la física de los muertos que caen. Unity da el paso de todos a la vez: con mil muertes casi
    /// seguidas, ese fotograma se iba a 30-40 ms y los de en medio a 9, y se veía a tirones. Los muertos no chocan entre ellos,
    /// solo con la ciudad: con muchos cayendo, los de lejos van en escenas de física aparte, cada una con su copia de los
    /// choques de la ciudad, y cada escena da su paso en un momento distinto. Los pasos son los mismos y caen igual.
    /// </summary>
    internal sealed class CrowdPhysicsTurns : IDisposable
    {
        /// <summary>Partes en las que se reparte cada paso. La 0 es la escena del juego, a la que le da el paso Unity.</summary>
        public const int Count = 4;

        /// <summary>Cuántos tienen que estar cayendo para repartirlos: con menos, cuatro pasos pequeños cuestan más que uno.</summary>
        private const int WorthSharing = 150;

        /// <summary>Muñecos de más que puede tener una escena antes de mudar a otra el que se va a usar.</summary>
        private const int Uneven = 8;

        /// <summary>Segundos que una escena sigue en marcha tras la última caída: los sombreros y las gafas ruedan hasta 6.</summary>
        private const double LingerTime = 7.0;

        /// <summary>Segundos que dura cada petición de ir a la vez que Unity (ver <see cref="KeepInStep"/>).</summary>
        private const double InStepTime = 1.0;

        private sealed class Turn
        {
            public Scene Scene;
            public PhysicsScene Physics;
            public int Falling;

            /// <summary>Pasos dados, contando los que no hicieron falta por no haber nadie cayendo.</summary>
            public long Done;

            public double ActiveUntil, InStepUntil;

            /// <summary>Da el paso a la vez que Unity: solo así salen bien los cuerpos interpolados.</summary>
            public bool InStep = true;
        }

        private static int _scenes; // Dos escenas no pueden llamarse igual, y las viejas tardan un poco en irse.
        private static bool _closing; // Al salir del juego ya cierra Unity las escenas.

        private readonly Turn[] _turns = new Turn[Count];
        private long _steps; // Los que ha dado Unity.

        static CrowdPhysicsTurns() => Application.quitting += () => _closing = true;

        public CrowdPhysicsTurns(GameObject pool)
        {
            _closing = false;
            pool.AddComponent<Beat>().Turns = this;
            Scene game = pool.scene;
            _turns[0] = new Turn { Scene = game };
            Collider[] city = Object.FindObjectsByType<Collider>();
            for (int i = 1; i < Count; i++)
            {
                Scene scene = SceneManager.CreateScene($"Física de los muertos {i} ({++_scenes})", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                _turns[i] = new Turn { Scene = scene, Physics = scene.GetPhysicsScene() };
                CopyCity(city, game, scene);
                _turns[i].Physics.Simulate(Time.fixedDeltaTime); // Que ordene los choques ahora y no en la primera matanza.
            }
        }

        public void Dispose()
        {
            for (int i = 1; i < Count; i++)
            {
                if (!_closing && Application.isPlaying && _turns[i].Scene.IsValid() && _turns[i].Scene.isLoaded)
                {
                    SceneManager.UnloadSceneAsync(_turns[i].Scene);
                }
            }
        }

        /// <summary>
        /// La escena para uno que va a caer lejos. Con pocos cayendo, la del juego; con muchos, la que tenga menos, o la suya si van parecidas.
        /// </summary>
        public int Choose(int current, int falling)
        {
            if (falling < WorthSharing)
            {
                return 0;
            }

            int best = 0;
            for (int i = 1; i < Count; i++)
            {
                if (_turns[i].Falling < _turns[best].Falling)
                {
                    best = i;
                }
            }

            return _turns[current].Falling <= _turns[best].Falling + Uneven ? current : best;
        }

        /// <summary>Lo muda a esa escena. Tiene que estar desactivado y sin padre.</summary>
        public void Move(GameObject doll, int turn) => SceneManager.MoveGameObjectToScene(doll, _turns[turn].Scene);

        public void CountFalling(int turn, int change) => _turns[turn].Falling += change;

        /// <summary>¿Va esa escena a la vez que Unity? Si no, nada de lo suyo puede ir interpolado.</summary>
        public bool InStep(int turn) => _turns[turn].InStep;

        /// <summary>Tiene algo cerca de la cámara que hay que interpolar: un rato a la vez que Unity.</summary>
        public void KeepInStep(int turn)
        {
            _turns[turn].InStep = true;
            _turns[turn].InStepUntil = Time.timeAsDouble + InStepTime;
        }

        /// <summary>Solo se reparte con muchos cayendo: con pocos, todas a la vez, como siempre.</summary>
        public void SetCrowded(bool crowded)
        {
            for (int i = 1; i < Count; i++)
            {
                _turns[i].InStep = !crowded || Time.timeAsDouble < _turns[i].InStepUntil;
            }
        }

        /// <summary>El primero de los que caen en las otras escenas al que da el rayo: <c>Physics</c> solo ve la del juego.</summary>
        public bool Raycast(Ray ray, float range, ref RaycastHit hit)
        {
            const int bodies = 1 << CrowdRagdoll.BodyLayer;
            bool found = false;
            for (int i = 1; i < Count; i++)
            {
                Turn turn = _turns[i];
                if ((turn.Falling > 0 || Time.timeAsDouble <= turn.ActiveUntil)
                    && turn.Physics.Raycast(ray.origin, ray.direction, out RaycastHit body, range, bodies, QueryTriggerInteraction.Ignore))
                {
                    hit = body;
                    range = body.distance;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Una vez por fotograma, después de que Unity haya dado los suyos. A las escenas repartidas, los pasos que les tocan; las que van a
        /// la vez ya los han dado y solo hay que interpolarlas.
        /// </summary>
        public void Step()
        {
            double sinceStep = (Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime;
            double clock = _steps + Math.Min(Math.Max(sinceStep, 0.0), 0.999);
            for (int i = 1; i < Count; i++)
            {
                Turn turn = _turns[i];
                if (!turn.InStep)
                {
                    Advance(i, (long)Math.Floor(clock - (double)i / Count));
                }
                else if (Time.timeAsDouble <= turn.ActiveUntil)
                {
                    turn.Physics.InterpolateBodies();
                }
            }
        }

        /// <summary>
        /// Con cada paso de Unity, justo antes: el de las escenas que van a la vez. Tiene que ser aquí, porque Unity interpola contando desde
        /// la hora a la que se dio el paso.
        /// </summary>
        private void StepTogether()
        {
            _steps++;
            for (int i = 1; i < Count; i++)
            {
                if (_turns[i].InStep)
                {
                    Advance(i, _steps);
                }
            }
        }

        /// <summary>Da los pasos que le falten a esa escena, si hay algo moviéndose en ella.</summary>
        private void Advance(int index, long due)
        {
            Turn turn = _turns[index];
            double time = Time.timeAsDouble;
            if (turn.Falling > 0)
            {
                turn.ActiveUntil = time + LingerTime;
            }
            else if (time > turn.ActiveUntil)
            {
                turn.Done = due;
                return;
            }

            for (; turn.Done < due; turn.Done++)
            {
                if (turn.InStep)
                {
                    turn.Physics.ResetInterpolationPoses();
                }

                turn.Physics.Simulate(Time.fixedDeltaTime);
            }
        }

        /// <summary>Avisa de cada paso de Unity.</summary>
        private sealed class Beat : MonoBehaviour
        {
            public CrowdPhysicsTurns Turns;

            private void FixedUpdate() => Turns.StepTogether();
        }

        /// <summary>Los choques de la ciudad en los que puede caer un muerto, en el mismo sitio de la otra escena.</summary>
        private static void CopyCity(Collider[] city, Scene game, Scene scene)
        {
            var root = new GameObject("Choques de la ciudad");
            SceneManager.MoveGameObjectToScene(root, scene);
            foreach (Collider shape in city)
            {
                if (shape.gameObject.scene != game || !shape.enabled || shape.isTrigger || shape is CharacterController || shape.attachedRigidbody != null || !HitsBodies(shape))
                {
                    continue;
                }

                var holder = new GameObject("Choque") { layer = shape.gameObject.layer };
                holder.transform.SetParent(root.transform, false);
                holder.transform.SetPositionAndRotation(shape.transform.position, shape.transform.rotation);
                holder.transform.localScale = shape.transform.lossyScale;
                Collider copy;
                switch (shape)
                {
                    case MeshCollider mesh:
                        var meshCopy = holder.AddComponent<MeshCollider>();
                        meshCopy.cookingOptions = mesh.cookingOptions;
                        meshCopy.convex = mesh.convex;
                        meshCopy.sharedMesh = mesh.sharedMesh;
                        copy = meshCopy;
                        break;

                    case BoxCollider box:
                        var boxCopy = holder.AddComponent<BoxCollider>();
                        boxCopy.center = box.center;
                        boxCopy.size = box.size;
                        copy = boxCopy;
                        break;

                    case SphereCollider sphere:
                        var sphereCopy = holder.AddComponent<SphereCollider>();
                        sphereCopy.center = sphere.center;
                        sphereCopy.radius = sphere.radius;
                        copy = sphereCopy;
                        break;

                    case CapsuleCollider capsule:
                        var capsuleCopy = holder.AddComponent<CapsuleCollider>();
                        capsuleCopy.center = capsule.center;
                        capsuleCopy.radius = capsule.radius;
                        capsuleCopy.height = capsule.height;
                        capsuleCopy.direction = capsule.direction;
                        copy = capsuleCopy;
                        break;

                    default:
                        Object.Destroy(holder);
                        continue;
                }

                copy.sharedMaterial = shape.sharedMaterial;
                copy.contactOffset = shape.contactOffset;
                copy.includeLayers = shape.includeLayers;
                copy.excludeLayers = shape.excludeLayers;
            }
        }

        private static bool HitsBodies(Collider shape)
        {
            const int bodies = 1 << CrowdRagdoll.BodyLayer;
            int layer = shape.gameObject.layer;
            return layer != CrowdRagdoll.BodyLayer && (shape.excludeLayers & bodies) == 0
                   && ((shape.includeLayers & bodies) != 0 || !Physics.GetIgnoreLayerCollision(CrowdRagdoll.BodyLayer, layer));
        }
    }
}
