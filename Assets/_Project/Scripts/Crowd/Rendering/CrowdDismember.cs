using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Articulaciones por las que se puede desmembrar un muñeco. Cada una suelta un hueso con física (y lo que cuelga de
    /// él) del hueso del que cuelga: el cuello suelta la cabeza, el hombro el brazo entero, el codo el antebrazo con la
    /// mano, la cintura el pecho (con brazos y cabeza), la cadera la pierna entera y la rodilla la pierna de abajo.
    /// </summary>
    public enum CutJoint
    {
        Neck = 0,
        LeftShoulder = 1,
        RightShoulder = 2,
        LeftElbow = 3,
        RightElbow = 4,
        Waist = 5,
        LeftHip = 6,
        RightHip = 7,
        LeftKnee = 8,
        RightKnee = 9,
    }

    /// <summary>Cómo queda el corte.</summary>
    public enum CutStyle : byte
    {
        /// <summary>Recto: cada triángulo se recorta por un plano perpendicular al hueso. Tajos y cortes.</summary>
        Clean = 0,

        /// <summary>Desgarrado: cada triángulo va entero con su trozo y el borde queda en picos. Solo explosiones.</summary>
        Torn = 1,
    }

    /// <summary>Qué ha roto el cuerpo: de eso sale qué se corta y cómo (ver <see cref="DismemberPlanner"/>).</summary>
    public enum DismemberCause : byte
    {
        /// <summary>Un filo que barre (guadaña, motosierra): corta todo lo que cruza su plano, en limpio.</summary>
        Slash = 0,

        /// <summary>Un filo que pasa por un punto (búmeran): corta solo la parte más cercana, en limpio.</summary>
        Sever = 1,

        /// <summary>Una explosión de cerca: suelta unas cuantas articulaciones (al azar, ver DismemberPlanner) y los trozos se desgarran.</summary>
        Blast = 2,
    }

    /// <summary>
    /// Qué articulaciones se cortan y cómo. Es todo lo que decide el resultado: el mismo plan sobre el mismo cuerpo da
    /// siempre la misma malla (se guarda y se reutiliza), los mismos trozos y los mismos huesos asomando.
    /// </summary>
    public readonly struct DismemberPlan
    {
        public const int JointCount = 10;
        public const int AllJoints = (1 << JointCount) - 1;

        /// <summary>Un bit por <see cref="CutJoint"/>.</summary>
        public readonly int Joints;
        public readonly CutStyle Style;

        public DismemberPlan(int joints, CutStyle style)
        {
            Joints = joints & AllJoints;
            Style = style;
        }

        public bool IsEmpty => Joints == 0;

        public bool Has(CutJoint joint) => (Joints & Bit(joint)) != 0;

        public static int Bit(CutJoint joint) => 1 << (int)joint;

        public override string ToString()
        {
            if (Joints == 0)
            {
                return "entero";
            }

            var names = new List<string>();
            for (int j = 0; j < JointCount; j++)
            {
                if ((Joints & (1 << j)) != 0)
                {
                    names.Add(((CutJoint)j).ToString());
                }
            }

            return $"{(Style == CutStyle.Clean ? "limpio" : "desgarrado")}: {string.Join(", ", names)}";
        }
    }

    /// <summary>
    /// Los huesos del muñeco que hacen falta para desmembrarlo: por cada <see cref="CutJoint"/>, el hueso que se suelta
    /// (<see cref="Child"/>, con Rigidbody y articulación), del que cuelga (<see cref="Stump"/>, donde queda el muñón) y
    /// el siguiente a lo largo del miembro (<see cref="Tip"/>, para saber hacia dónde va). Se buscan por su nombre de
    /// Mixamo, como en el generador del ragdoll.
    /// </summary>
    public sealed class CrowdSkeleton
    {
        public readonly Transform Hips;
        public readonly Transform Neck;
        public readonly Transform Head;
        public readonly Transform HeadTop;
        public readonly Transform[] Child = new Transform[DismemberPlan.JointCount];
        public readonly Transform[] Stump = new Transform[DismemberPlan.JointCount];
        public readonly Transform[] Tip = new Transform[DismemberPlan.JointCount];
        public readonly Rigidbody[] Body = new Rigidbody[DismemberPlan.JointCount];

        /// <summary>Lo que sigue a cada miembro más allá de su último hueso con física (la mano, el pie).</summary>
        public readonly Transform[] End = new Transform[DismemberPlan.JointCount];

        /// <summary>Articulaciones que este muñeco puede cortar (un bit por <see cref="CutJoint"/>).</summary>
        public readonly int Available;

        public CrowdSkeleton(Transform root, Rigidbody chest, Transform hips)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);

            Transform Find(string name)
            {
                foreach (Transform bone in all)
                {
                    string full = bone.name;
                    if (full.EndsWith(name, System.StringComparison.Ordinal)
                        && (full.Length == name.Length || full[full.Length - name.Length - 1] == ':'))
                    {
                        return bone;
                    }
                }

                return null;
            }

            Hips = hips != null ? hips : Find("Hips");
            Neck = Find("Neck");
            Head = Find("Head");
            HeadTop = Find("HeadTop_End");
            Transform chestBone = chest != null ? chest.transform : Find("Spine1");

            void Set(CutJoint joint, Transform child, Transform tip, Transform end = null)
            {
                int j = (int)joint;
                if (child == null || child.parent == null || !child.TryGetComponent(out Rigidbody body)
                    || !child.TryGetComponent(out CharacterJoint _))
                {
                    return;
                }

                Child[j] = child;
                Stump[j] = child.parent;
                Tip[j] = tip;
                End[j] = end;
                Body[j] = body;
            }

            Set(CutJoint.Neck, Head, HeadTop);
            Set(CutJoint.Waist, chestBone, Neck);
            foreach ((string side, CutJoint shoulder, CutJoint elbow, CutJoint hip, CutJoint knee) in new[]
                     {
                         ("Left", CutJoint.LeftShoulder, CutJoint.LeftElbow, CutJoint.LeftHip, CutJoint.LeftKnee),
                         ("Right", CutJoint.RightShoulder, CutJoint.RightElbow, CutJoint.RightHip, CutJoint.RightKnee),
                     })
            {
                Transform arm = Find(side + "Arm");
                Transform foreArm = Find(side + "ForeArm");
                Transform hand = Find(side + "Hand");
                Transform upLeg = Find(side + "UpLeg");
                Transform leg = Find(side + "Leg");
                Transform foot = Find(side + "Foot");
                Set(shoulder, arm, foreArm, hand);
                Set(elbow, foreArm, hand, hand);
                Set(hip, upLeg, leg, foot);
                Set(knee, leg, foot, Find(side + "ToeBase") ?? foot);
            }

            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                Available |= Child[j] != null ? 1 << j : 0;
            }
        }

        /// <summary>La articulación que suelta ese cuerpo; -1 si no es ninguna (la cadera, que es la raíz).</summary>
        public int JointOf(Rigidbody body)
        {
            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                if (body != null && Body[j] == body)
                {
                    return j;
                }
            }

            return -1;
        }
    }

    /// <summary>
    /// Decide qué se corta según lo que ha roto el cuerpo. No hay azar: con el mismo golpe sobre la misma postura sale
    /// siempre el mismo plan.
    /// <list type="bullet">
    /// <item><b>Tajo</b>: el plano del filo pasa por el punto de impacto. Se sigue cada cadena de huesos (columna hasta la
    /// coronilla, cada brazo hasta la punta de la mano, cada pierna hasta el pie) y, donde la cruza el plano, se corta la
    /// articulación más cercana: por encima del arranque del cuello, la cabeza; en el tronco, la cintura; en el brazo, el
    /// hombro o el codo; en la pierna, la cadera o la rodilla. Un tajo a la altura del pecho parte el tronco y, de paso,
    /// los antebrazos que cuelgan a esa altura.</item>
    /// <item><b>Corte</b>: solo la articulación de la parte del cuerpo más cercana al punto.</item>
    /// <item><b>Explosión</b>: desgarradas, según uno de los patrones de <see cref="BlastPatterns"/> (unas veces todas, otras pocas).</item>
    /// </list>
    /// </summary>
    public static class DismemberPlanner
    {
        /// <summary>Dónde se corta el brazo según por dónde lo cruce el plano: hasta aquí (del húmero), el hombro.</summary>
        private const float ShoulderShare = 0.45f;

        /// <summary>Igual con el muslo: hasta aquí, la cadera; más abajo, la rodilla.</summary>
        private const float HipShare = 0.35f;

        /// <summary>Del pecho al cuello, a partir de aquí ya es la cabeza lo que salta.</summary>
        private const float NeckShare = 0.7f;

        public static DismemberPlan Plan(CrowdSkeleton skeleton, DismemberCause cause, Vector3 point, Vector3 normal,
            Rigidbody nearest, uint seed = 0u)
        {
            int joints = cause switch
            {
                DismemberCause.Blast => BlastJoints(seed),
                DismemberCause.Sever => SeverJoint(skeleton, nearest),
                _ => SlashJoints(skeleton, point, normal),
            };

            return new DismemberPlan(joints & skeleton.Available, cause == DismemberCause.Blast ? CutStyle.Torn : CutStyle.Clean);
        }

        /// <summary>
        /// Cómo revienta cada uno en una explosión: no todos saltan en el mismo número de trozos. Un repertorio corto de
        /// patrones (y su espejo), no cualquier combinación: cada plan distinto guarda su malla cortada en la caché de
        /// <see cref="CrowdCutMesh"/>, y con 1024 posibles por cuerpo se llenaba la memoria. Peso, articulaciones (del lado
        /// izquierdo; el espejo cambia izquierda por derecha).
        /// </summary>
        private static readonly (float Weight, int Joints)[] BlastPatterns =
        {
            (0.18f, DismemberPlan.AllJoints), // Hecho pedazos.
            (0.14f, Bits(CutJoint.Waist)), // Partido en dos.
            (0.12f, Bits(CutJoint.Neck, CutJoint.Waist)), // Sin cabeza y partido.
            (0.12f, Bits(CutJoint.LeftShoulder, CutJoint.LeftHip)), // Un brazo y una pierna.
            (0.10f, Bits(CutJoint.Neck, CutJoint.LeftShoulder, CutJoint.RightShoulder)), // Cabeza y brazos.
            (0.10f, Bits(CutJoint.LeftHip, CutJoint.RightHip)), // Sin piernas.
            (0.08f, Bits(CutJoint.LeftShoulder)), // Solo un brazo.
            (0.08f, Bits(CutJoint.Neck, CutJoint.LeftKnee, CutJoint.RightElbow)), // Trozos sueltos.
            (0.08f, Bits(CutJoint.Waist, CutJoint.LeftShoulder, CutJoint.RightHip, CutJoint.Neck)), // Casi entero en pedazos.
        };

        private static int Bits(params CutJoint[] joints)
        {
            int bits = 0;
            foreach (CutJoint joint in joints)
            {
                bits |= DismemberPlan.Bit(joint);
            }

            return bits;
        }

        /// <summary>Patrón de <see cref="BlastPatterns"/> según la semilla de la muerte: la misma muerte acaba igual.</summary>
        private static int BlastJoints(uint seed)
        {
            var random = new Unity.Mathematics.Random(seed * 2654435761u | 1u);
            float total = 0f;
            foreach ((float weight, _) in BlastPatterns)
            {
                total += weight;
            }

            float pick = random.NextFloat(total);
            int joints = BlastPatterns[BlastPatterns.Length - 1].Joints;
            foreach ((float weight, int pattern) in BlastPatterns)
            {
                if ((pick -= weight) < 0f)
                {
                    joints = pattern;
                    break;
                }
            }

            return random.NextBool() ? Mirror(joints) : joints;
        }

        /// <summary>Todas las maneras de reventar (<see cref="BlastPatterns"/> y sus espejos, sin repetir) de ese muñeco.</summary>
        internal static List<DismemberPlan> BlastPlans(CrowdSkeleton skeleton)
        {
            var plans = new List<DismemberPlan>();
            foreach ((_, int pattern) in BlastPatterns)
            {
                foreach (int joints in new[] { pattern, Mirror(pattern) })
                {
                    var plan = new DismemberPlan(joints & skeleton.Available, CutStyle.Torn);
                    if (!plan.IsEmpty && !plans.Exists(other => other.Joints == plan.Joints))
                    {
                        plans.Add(plan);
                    }
                }
            }

            return plans;
        }

        /// <summary>Cambia izquierda por derecha.</summary>
        private static int Mirror(int joints)
        {
            int mirrored = joints & (DismemberPlan.Bit(CutJoint.Neck) | DismemberPlan.Bit(CutJoint.Waist));
            (CutJoint, CutJoint)[] pairs =
            {
                (CutJoint.LeftShoulder, CutJoint.RightShoulder), (CutJoint.LeftElbow, CutJoint.RightElbow),
                (CutJoint.LeftHip, CutJoint.RightHip), (CutJoint.LeftKnee, CutJoint.RightKnee),
            };
            foreach ((CutJoint left, CutJoint right) in pairs)
            {
                if ((joints & DismemberPlan.Bit(left)) != 0)
                {
                    mirrored |= DismemberPlan.Bit(right);
                }

                if ((joints & DismemberPlan.Bit(right)) != 0)
                {
                    mirrored |= DismemberPlan.Bit(left);
                }
            }

            return mirrored;
        }

        private static int SeverJoint(CrowdSkeleton skeleton, Rigidbody nearest)
        {
            int joint = skeleton.JointOf(nearest);
            return joint >= 0 ? 1 << joint : DismemberPlan.Bit(CutJoint.Waist); // La cadera: se parte por el tronco.
        }

        private static int SlashJoints(CrowdSkeleton skeleton, Vector3 point, Vector3 normal)
        {
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            int joints = 0;

            // El tronco: de la cadera a la coronilla.
            Transform neck = skeleton.Neck;
            Transform head = skeleton.Head;
            Transform chest = skeleton.Child[(int)CutJoint.Waist];
            if (skeleton.Hips != null && chest != null && neck != null && head != null)
            {
                Vector3 top = skeleton.HeadTop != null
                    ? skeleton.HeadTop.position
                    : head.position + (head.position - neck.position) * 1.6f;
                Vector3[] spine = { skeleton.Hips.position, chest.parent.position, chest.position, neck.position, head.position, top };
                if (Crossing(spine, point, normal, out int segment, out float t))
                {
                    bool headOff = segment >= 3 || (segment == 2 && t >= NeckShare);
                    joints |= DismemberPlan.Bit(headOff ? CutJoint.Neck : CutJoint.Waist);
                }
            }

            // Brazos: del hombro (la clavícula) a la punta de la mano.
            joints |= Limb(skeleton, CutJoint.LeftShoulder, CutJoint.LeftElbow, ShoulderShare, point, normal);
            joints |= Limb(skeleton, CutJoint.RightShoulder, CutJoint.RightElbow, ShoulderShare, point, normal);

            // Piernas: de la cadera a la punta del pie.
            joints |= Limb(skeleton, CutJoint.LeftHip, CutJoint.LeftKnee, HipShare, point, normal);
            joints |= Limb(skeleton, CutJoint.RightHip, CutJoint.RightKnee, HipShare, point, normal);

            if ((joints & skeleton.Available) == 0)
            {
                // El plano no cruza nada (pasa por encima o por debajo): lo más cercano al punto.
                float best = float.MaxValue;
                for (int j = 0; j < DismemberPlan.JointCount; j++)
                {
                    if (skeleton.Child[j] == null)
                    {
                        continue;
                    }

                    float distance = (skeleton.Child[j].position - point).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        joints = 1 << j;
                    }
                }
            }

            return joints;
        }

        /// <summary>
        /// Un miembro de dos tramos (brazo: hombro y codo; pierna: cadera y rodilla). Donde lo cruza el plano: en el primer
        /// tramo, antes de <paramref name="upperShare"/>, se corta la articulación de arriba; si no, la de abajo.
        /// </summary>
        private static int Limb(CrowdSkeleton skeleton, CutJoint upper, CutJoint lower, float upperShare, Vector3 point, Vector3 normal)
        {
            Transform root = skeleton.Child[(int)upper];
            Transform middle = skeleton.Child[(int)lower];
            Transform end = skeleton.End[(int)lower];
            if (root == null || middle == null || end == null)
            {
                return 0;
            }

            Vector3 tip = skeleton.End[(int)lower] != skeleton.Tip[(int)lower]
                ? end.position
                : end.position + (end.position - middle.position) * 0.35f; // La mano sigue un poco más allá de su hueso.
            Vector3[] chain = { skeleton.Stump[(int)upper].position, root.position, middle.position, skeleton.Tip[(int)lower].position, tip };
            int joints = 0;
            for (int segment = 0; segment + 1 < chain.Length; segment++)
            {
                if (!Crosses(chain[segment], chain[segment + 1], point, normal, out float t))
                {
                    continue;
                }

                bool top = segment == 0 || (segment == 1 && t < upperShare);
                joints |= DismemberPlan.Bit(top ? upper : lower);
            }

            return joints;
        }

        private static bool Crosses(Vector3 from, Vector3 to, Vector3 point, Vector3 normal, out float t)
        {
            float a = Vector3.Dot(from - point, normal);
            float b = Vector3.Dot(to - point, normal);
            t = 0f;
            if ((a > 0f) == (b > 0f) || Mathf.Abs(a - b) < 1e-6f)
            {
                return false;
            }

            t = a / (a - b);
            return true;
        }

        /// <summary>El tramo de la cadena que cruza el plano más cerca del punto de impacto, y por dónde lo cruza.</summary>
        private static bool Crossing(Vector3[] chain, Vector3 point, Vector3 normal, out int segment, out float t)
        {
            segment = -1;
            t = 0f;
            float best = float.MaxValue;
            for (int i = 0; i + 1 < chain.Length; i++)
            {
                if (!Crosses(chain[i], chain[i + 1], point, normal, out float at))
                {
                    continue;
                }

                float distance = (Vector3.Lerp(chain[i], chain[i + 1], at) - point).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    segment = i;
                    t = at;
                }
            }

            return segment >= 0;
        }
    }

    /// <summary>Una tapa de la malla cortada, en el espacio de la malla.</summary>
    internal struct CutCap
    {
        /// <summary>La articulación cortada (<see cref="CutJoint"/>), o -1 si es la junta entre dos trozos que no colgaban uno del otro.</summary>
        public int Joint;

        /// <summary>Es del trozo que se suelta (si no, del que se queda con el muñón).</summary>
        public bool ChildSide;

        /// <summary>La tapa principal de ese lado del corte: de ella sale el hueso.</summary>
        public bool Primary;

        /// <summary>Índice del hueso de la malla que la mueve.</summary>
        public int Bone;

        /// <summary>El trozo que cierra.</summary>
        public int Piece;

        /// <summary>Ese trozo, en el shader (ver <see cref="CrowdCutMesh.PieceOf"/>).</summary>
        public int Number;

        public Vector3 Center;
        public Vector3 Right;   // Semiejes de la tapa, con su largo (en el torso: derecha y delante del cuerpo).
        public Vector3 Front;
        public Vector3 Outward; // Sale del trozo.
    }

    /// <summary>Una malla de cuerpo desmembrada según un plan y sus tapas.</summary>
    internal sealed class CutMesh
    {
        public Mesh Mesh;
        public readonly List<CutCap> Caps = new List<CutCap>();
    }

    /// <summary>
    /// Hace la malla desmembrada de un cuerpo según un <see cref="DismemberPlan"/>. Es una sola malla con los mismos huesos:
    /// cada triángulo va con un trozo (el cuerpo o lo que suelta cada corte) y sus vértices solo con huesos de ese trozo
    /// (los de fuera pasan al hueso del corte), así que al soltarse las articulaciones nada se estira.
    /// <para>En limpio, cada corte es un plano perpendicular al hueso por la articulación (en el cuello, a media altura;
    /// en la cintura, a la altura del pecho, como el tajo de siempre). Los triángulos de alrededor (los que mueven sobre
    /// todo el hueso que se suelta o el del muñón) se recortan justo en él, así que la ropa y la piel acaban rectas, sin
    /// picos. En desgarrado (explosiones) cada triángulo va entero con su trozo y el borde queda dentado; menos donde el
    /// miembro es una pieza suelta metida en el cuerpo (la cabeza, muchas piernas): no hay costura que rasgar, y se corta
    /// por el plano (ver <see cref="Seamless"/>).</para>
    /// <para>Cada trozo se cierra por donde se separa: la tapa es una cara de verdad que el shader pinta como la sección
    /// (<c>_CROWD_CAPS</c>): en la UV0, su sitio en la sección corrido 4 en x (miembros) o 10 (el torso, con órganos);
    /// en la UV1, lo lejos que está del centro (0..1) y, si el borde es ropa, 1 + su columna del atlas.</para>
    /// Las mallas se guardan por cuerpo, plan y estilo: la segunda vez es inmediata. Los cadáveres las dibujan toda la partida
    /// (<see cref="CrowdCorpses"/>): ninguna se puede destruir antes que ellos.
    /// </summary>
    internal static class CrowdCutMesh
    {
        /// <summary>Corrimiento de la UV0.x de las tapas: miembros y torso (el atlas va de 0 a 1).</summary>
        private const float LimbCapOffset = 4f;
        private const float TorsoCapOffset = 10f;

        /// <summary>Dónde va el plano a lo largo del hueso que se suelta (en parte de su largo): un poco por debajo de la
        /// articulación, para que el corte quede en el miembro y no en el tronco.</summary>
        private const float ShoulderOffset = 0.08f;
        private const float HipOffset = 0.15f;

        /// <summary>El corte del cuello, entre el arranque del cuello (0) y la cabeza (1).</summary>
        private const float NeckHeight = 0.45f;

        /// <summary>Lo más que se rellena en línea recta al empalmar un borde abierto, en partes de lo que sí hay de él.</summary>
        private const float JoinMax = 0.4f;

        private const float Epsilon = 1e-6f;

        private static readonly Dictionary<(Mesh, int, CutStyle), CutMesh> Cache = new Dictionary<(Mesh, int, CutStyle), CutMesh>();

        // ------------------------------------------------------------ Los trozos, en el shader

        /// <summary>
        /// El número en el shader (CrowdJoltPivot) del trozo que suelta esa articulación; 0 es el cuerpo, lo que se queda con la cadera
        /// (-1: ninguna). No depende del plan: con él se sabe de qué punto cuelga lo que salta el trozo con una explosión.
        /// </summary>
        public static int PieceOf(int joint) => joint + 1;

        /// <summary>Con qué trozo va la cabeza, y con ella el sombrero y las gafas.</summary>
        public static int HeadPiece(DismemberPlan plan) =>
            PieceOf(plan.Has(CutJoint.Neck) ? (int)CutJoint.Neck : plan.Has(CutJoint.Waist) ? (int)CutJoint.Waist : -1);

        /// <summary>El de un trozo de una malla (0, el cuerpo; k + 1, lo que suelta el corte k).</summary>
        private static int NumberOf(int piece, List<Cut> cuts) => piece > 0 ? PieceOf((int)cuts[piece - 1].Joint) : 0;

        /// <summary>
        /// Le da al shader la articulación de la que cuelga cada trozo. Vale para todos: comparten el esqueleto y la pose de reposo.
        /// </summary>
        /// <param name="body">Cualquiera de los cuerpos.</param>
        public static void SharePieces(Mesh body, Transform[] bones, CrowdSkeleton skeleton)
        {
            Matrix4x4[] bindposes = body.bindposes;
            var pieces = new Vector4[PieceOf(DismemberPlan.JointCount)];
            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                int bone = skeleton.Child[j] != null ? System.Array.IndexOf(bones, skeleton.Child[j]) : -1;
                if (bone >= 0 && bone < bindposes.Length)
                {
                    Vector4 joint = bindposes[bone].inverse.GetColumn(3);
                    joint.w = bone;
                    pieces[PieceOf(j)] = joint;
                }
            }

            Shader.SetGlobalVectorArray("_CrowdPieces", pieces);
        }

        private struct Cut
        {
            public CutJoint Joint;
            public int Child;
            public int Stump;
            public bool StumpHasOneChild;
            public Vector3 Point;
            public Vector3 Normal; // Hacia el trozo que se suelta.
            public bool Plane; // Se corta recto por su plano (si no, por entre los triángulos).
        }

        public static bool IsCutMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return false;
            }

            foreach (CutMesh cut in Cache.Values)
            {
                if (cut.Mesh == mesh)
                {
                    return true;
                }
            }

            return false;
        }

        public static CutMesh Get(Mesh source, Transform[] bones, CrowdSkeleton skeleton, DismemberPlan plan, Vector3 forwardInMesh)
        {
            if (source == null || plan.IsEmpty)
            {
                return null;
            }

            if (Cache.TryGetValue((source, plan.Joints, plan.Style), out CutMesh cached) && cached != null && cached.Mesh != null)
            {
                return cached;
            }

            CutMesh built = Build(source, bones, skeleton, plan, forwardInMesh);
            if (built != null)
            {
                Cache[(source, plan.Joints, plan.Style)] = built;
            }

            return built;
        }

        // ------------------------------------------------------------ Varios a la vez

        private static readonly List<(Mesh Source, BoneData Bones, DismemberPlan Plan, Vector3 Forward)> Requests =
            new List<(Mesh, BoneData, DismemberPlan, Vector3)>();

        /// <summary>
        /// Apunta una malla cortada que hará falta en este frame (ver <see cref="BuildRequested"/>). Si ya está hecha, nada.
        /// </summary>
        public static void Request(Mesh source, Transform[] bones, CrowdSkeleton skeleton, DismemberPlan plan, Vector3 forwardInMesh)
        {
            if (IsMissing(source, plan))
            {
                Requests.Add((source, Bones(bones, skeleton), plan, forwardInMesh));
            }
        }

        /// <summary>Esa malla cortada ni está hecha ni apuntada.</summary>
        private static bool IsMissing(Mesh source, DismemberPlan plan)
        {
            if (source == null || plan.IsEmpty
                || (Cache.TryGetValue((source, plan.Joints, plan.Style), out CutMesh cached) && cached != null && cached.Mesh != null))
            {
                return false;
            }

            foreach ((Mesh s, BoneData _, DismemberPlan p, Vector3 _) in Requests)
            {
                if (s == source && p.Joints == plan.Joints && p.Style == plan.Style)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Mallas calculadas por delante de la que se está creando en <see cref="PrebuildBlasts"/>, por núcleo: ocupan mucho.</summary>
        private const int PrebuildAhead = 2;

        /// <summary>
        /// Hace ya las mallas de todas las maneras de reventar de esos cuerpos (las de los tajos, que dependen de por dónde
        /// pase el filo, se siguen haciendo cuando hacen falta). Para la carga de la partida: con todas las siluetas son más de 2.000
        /// mallas. Los demás núcleos van calculando las siguientes mientras este crea las que ya están, y las listas de una sirven
        /// para otra. Con eso las 2.171 mallas de la Gran Vía pasaron de 2,9 a 1,4 s.
        /// </summary>
        public static void PrebuildBlasts(List<Mesh> bodies, Transform[] bones, CrowdSkeleton skeleton, Vector3 forwardInMesh)
        {
            BuildRequested(); // Lo que hubiera apuntado, para no hacerlo dos veces.
            ReadyThreads();
            BoneData data = Bones(bones, skeleton);
            var missing = new List<(Mesh Body, SourceData Source, DismemberPlan Plan)>();
            var seen = new HashSet<(Mesh, int, CutStyle)>();
            foreach (DismemberPlan plan in DismemberPlanner.BlastPlans(skeleton))
            {
                foreach (Mesh body in bodies)
                {
                    if (IsMissing(body, plan) && seen.Add((body, plan.Joints, plan.Style)) && Source(body) != null)
                    {
                        missing.Add((body, Source(body), plan));
                    }
                }
            }

            var spares = new System.Collections.Concurrent.ConcurrentBag<Built>();
            var tasks = new System.Threading.Tasks.Task<Built>[missing.Count];
            void Begin(int i)
            {
                if (i < tasks.Length)
                {
                    tasks[i] = System.Threading.Tasks.Task.Run(() =>
                        Compute(missing[i].Source, data, missing[i].Plan, forwardInMesh, spares.TryTake(out Built spare) ? spare : null));
                }
            }

            int ahead = Mathf.Clamp(System.Environment.ProcessorCount - 1, 2, 16) * PrebuildAhead;
            for (int i = 0; i < ahead; i++)
            {
                Begin(i);
            }

            for (int i = 0; i < tasks.Length; i++)
            {
                Built built = tasks[i].Result;
                tasks[i] = null;
                Begin(i + ahead);
                if (built != null)
                {
                    (Mesh body, SourceData source, DismemberPlan plan) = missing[i];
                    Cache[(body, plan.Joints, plan.Style)] = Finish(source, built, plan);
                    built.Result = null; // Es de la malla: la siguiente estrena la suya.
                    spares.Add(built);
                }
            }
        }

        /// <summary>
        /// Destruye todas las mallas cortadas, con lo leído de sus cuerpos. Al acabar la partida: Unity no las recoge sola (son
        /// <see cref="HideFlags.DontSave"/>) y en el editor se quedaban en memoria, cientos de MB más cada vez que se paraba Play.
        /// </summary>
        public static void Clear()
        {
            foreach (CutMesh cut in Cache.Values)
            {
                if (cut != null && cut.Mesh != null)
                {
                    Object.DestroyImmediate(cut.Mesh); // Destroy espera al final del frame, y al parar Play ya no hay más.
                }
            }

            Cache.Clear();
            Sources.Clear();
            Requests.Clear();
        }

        private static readonly Unity.Profiling.ProfilerMarker MarkerSource = new Unity.Profiling.ProfilerMarker("CutMesh.Source");
        private static readonly Unity.Profiling.ProfilerMarker MarkerCompute = new Unity.Profiling.ProfilerMarker("CutMesh.Compute");
        private static readonly Unity.Profiling.ProfilerMarker MarkerFinish = new Unity.Profiling.ProfilerMarker("CutMesh.Finish");

        private static bool _threadsReady;

        /// <summary>
        /// El pool de hilos de .NET arranca con pocos y crea los demás despacio (medio segundo cada uno): sin esto, en el primer
        /// tajo el hilo principal se hacía casi todas las mallas él solo.
        /// </summary>
        private static void ReadyThreads()
        {
            if (_threadsReady)
            {
                return;
            }

            _threadsReady = true;
            System.Threading.ThreadPool.GetMinThreads(out int workers, out int ports);
            int wanted = Mathf.Clamp(System.Environment.ProcessorCount - 1, 2, 16);
            if (workers < wanted)
            {
                System.Threading.ThreadPool.SetMinThreads(wanted, ports);
            }
        }

        /// <summary>
        /// Hace a la vez, en varios hilos, las mallas apuntadas con <see cref="Request"/>, y las deja en la caché: así un
        /// tajo que parte a cinco no espera a que se corten de una en una. Sigue siendo en este mismo frame.
        /// </summary>
        public static void BuildRequested()
        {
            if (Requests.Count == 0)
            {
                return;
            }

            ReadyThreads();
            int count = Requests.Count;
            var sources = new SourceData[count];
            using (MarkerSource.Auto()) for (int i = 0; i < count; i++)
            {
                sources[i] = Source(Requests[i].Source);
            }

            var built = new Built[count];
            using (MarkerCompute.Auto()) if (count == 1)
            {
                built[0] = sources[0] != null ? Compute(sources[0], Requests[0].Bones, Requests[0].Plan, Requests[0].Forward) : null;
            }
            else
            {
                System.Threading.Tasks.Parallel.For(0, count, i =>
                {
                    built[i] = sources[i] != null ? Compute(sources[i], Requests[i].Bones, Requests[i].Plan, Requests[i].Forward) : null;
                });
            }

            using (MarkerFinish.Auto()) for (int i = 0; i < count; i++)
            {
                if (built[i] != null)
                {
                    DismemberPlan plan = Requests[i].Plan;
                    Cache[(Requests[i].Source, plan.Joints, plan.Style)] = Finish(sources[i], built[i], plan);
                }
            }

            Requests.Clear();
        }

        /// <summary>Lo que se lee una vez de cada malla de origen (en el hilo principal) y luego se usa en cualquier hilo.</summary>
        internal sealed class SourceData
        {
            public string Name;
            public Bounds Bounds;
            public BoneWeight[] Weights;
            public Matrix4x4[] Bindposes;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector4[] Tangents;
            public Color32[] Colors;
            public List<Vector4>[] Uvs;
            public int[][] Triangles;
            public RangeInt Skin;
            public RangeInt WholeUpper;
            public int[] Welded;
            public int Seamless = -1; // Ver CrowdCutMesh.Seamless; -1, aún sin mirar.
        }

        /// <summary>Los huesos que interesan, por su índice en la lista de huesos de la malla.</summary>
        private sealed class BoneData
        {
            public int Count;
            public int[] Parent; // El antepasado más cercano que también es hueso de la malla; -1 si no hay.
            public int[] DirectParent; // El padre, si es hueso de la malla; -1 si no.
            public int[] Child;
            public int[] Stump;
            public int[] Tip;
            public int Hips;
        }

        private static readonly Dictionary<Mesh, SourceData> Sources = new Dictionary<Mesh, SourceData>();

        internal static SourceData Source(Mesh source)
        {
            if (Sources.TryGetValue(source, out SourceData data))
            {
                return data;
            }

            BoneWeight[] weights = source.isReadable ? source.boneWeights : null;
            if (weights == null || weights.Length != source.vertexCount)
            {
                Sources[source] = null;
                return null;
            }

            data = new SourceData
            {
                Name = source.name,
                Bounds = source.bounds,
                Weights = weights,
                Bindposes = source.bindposes,
                Vertices = source.vertices,
                Normals = source.normals,
                Tangents = source.tangents,
                Colors = source.colors32,
                Uvs = new List<Vector4>[8],
                Triangles = new int[source.subMeshCount][],
                Skin = CrowdLookBook.SkinVertices(source),
                WholeUpper = CrowdLookBook.WholeUpperVertices(source),
            };

            for (int c = 0; c < data.Uvs.Length; c++)
            {
                if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + c))
                {
                    data.Uvs[c] = new List<Vector4>(data.Vertices.Length);
                    source.GetUVs(c, data.Uvs[c]);
                }
            }

            for (int s = 0; s < data.Triangles.Length; s++)
            {
                data.Triangles[s] = source.GetTriangles(s);
            }

            // Los vértices repetidos por las costuras de UV o de normales cuentan como uno (misma posición).
            Vector3[] vertices = data.Vertices;
            data.Welded = new int[vertices.Length];
            var byPosition = new Dictionary<Vector3, int>(vertices.Length);
            for (int v = 0; v < vertices.Length; v++)
            {
                if (!byPosition.TryGetValue(vertices[v], out int first))
                {
                    first = v;
                    byPosition[vertices[v]] = v;
                }

                data.Welded[v] = first;
            }

            Sources[source] = data;
            return data;
        }

        private static BoneData Bones(Transform[] bones, CrowdSkeleton skeleton)
        {
            var data = new BoneData
            {
                Count = bones.Length,
                Parent = new int[bones.Length],
                DirectParent = new int[bones.Length],
                Child = new int[DismemberPlan.JointCount],
                Stump = new int[DismemberPlan.JointCount],
                Tip = new int[DismemberPlan.JointCount],
                Hips = skeleton.Hips != null ? System.Array.IndexOf(bones, skeleton.Hips) : -1,
            };

            for (int b = 0; b < bones.Length; b++)
            {
                data.Parent[b] = -1;
                data.DirectParent[b] = bones[b] != null && bones[b].parent != null ? System.Array.IndexOf(bones, bones[b].parent) : -1;
                for (Transform t = bones[b] != null ? bones[b].parent : null; t != null; t = t.parent)
                {
                    int index = System.Array.IndexOf(bones, t);
                    if (index >= 0)
                    {
                        data.Parent[b] = index;
                        break;
                    }
                }
            }

            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                data.Child[j] = skeleton.Child[j] != null ? System.Array.IndexOf(bones, skeleton.Child[j]) : -1;
                data.Stump[j] = skeleton.Stump[j] != null ? System.Array.IndexOf(bones, skeleton.Stump[j]) : -1;
                data.Tip[j] = skeleton.Tip[j] != null ? System.Array.IndexOf(bones, skeleton.Tip[j]) : -1;
            }

            return data;
        }

        /// <summary>
        /// La malla cortada aún sin crear (listas): sale de <see cref="Compute"/>, en cualquier hilo. Creada la malla, sus listas
        /// valen para calcular otra.
        /// </summary>
        private sealed class Built
        {
            public CutMesh Result;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector4> Tangents = new List<Vector4>();
            public readonly List<Color32> Colors = new List<Color32>();
            public readonly List<Vector4>[] Uvs = new List<Vector4>[8]; // Los que lleva esta malla; el resto, null.
            public readonly List<BoneWeight> Weights = new List<BoneWeight>();
            public List<int>[] SubMeshes = System.Array.Empty<List<int>>();
            public bool HasNormals;
            public bool HasTangents;
            public bool HasColors;

            // Solo para las cuentas.
            public readonly List<bool> Skin = new List<bool>();
            public readonly List<int> Welded = new List<int>();
            public readonly List<(int A, int B, int C, int Piece, int SubMesh)> Triangles = new List<(int A, int B, int C, int Piece, int SubMesh)>();
            public readonly List<Vector4> Ink = new List<Vector4>();
            private readonly List<Vector4>[] _uvs = new List<Vector4>[8];
            private List<int>[] _subMeshes = System.Array.Empty<List<int>>();

            /// <summary>Todo vacío y con sitio de sobra: una lista que crece a saltos se copia entera y tira la anterior.</summary>
            public void Clear(SourceData source, bool hasNormals, bool hasTangents, bool hasColors)
            {
                int count = source.Vertices.Length + source.Vertices.Length / 4;
                HasNormals = hasNormals;
                HasTangents = hasTangents;
                HasColors = hasColors;
                Empty(Vertices, count);
                Empty(Normals, hasNormals ? count : 0);
                Empty(Tangents, hasTangents ? count : 0);
                Empty(Colors, hasColors ? count : 0);
                Empty(Weights, count);
                Empty(Skin, count);
                Empty(Welded, count);
                Empty(Ink, count);
                for (int c = 0; c < Uvs.Length; c++)
                {
                    Uvs[c] = null;
                    if (source.Uvs[c] != null || c == 1) // La UV1 siempre: la llevan las tapas.
                    {
                        Uvs[c] = _uvs[c] ??= new List<Vector4>();
                        Empty(Uvs[c], count);
                    }
                }

                if (_subMeshes.Length < source.Triangles.Length)
                {
                    System.Array.Resize(ref _subMeshes, source.Triangles.Length);
                }

                SubMeshes = new List<int>[source.Triangles.Length];
                int all = 0;
                for (int s = 0; s < SubMeshes.Length; s++)
                {
                    int length = source.Triangles[s].Length;
                    all += length / 3;
                    SubMeshes[s] = _subMeshes[s] ??= new List<int>();
                    Empty(SubMeshes[s], length + length / 8);
                }

                Empty(Triangles, all + all / 8);
            }

            private static void Empty<T>(List<T> list, int room)
            {
                list.Clear();
                if (list.Capacity < room)
                {
                    list.Capacity = room;
                }
            }
        }

        private static CutMesh Build(Mesh source, Transform[] bones, CrowdSkeleton skeleton, DismemberPlan plan, Vector3 forwardInMesh)
        {
            SourceData data = Source(source);
            if (data == null)
            {
                return null;
            }

            Built built = Compute(data, Bones(bones, skeleton), plan, forwardInMesh);
            return built != null ? Finish(data, built, plan) : null;
        }

        /// <summary>Crea la malla (hilo principal).</summary>
        private static CutMesh Finish(SourceData source, Built built, DismemberPlan plan)
        {
            var mesh = new Mesh { name = source.Name + (plan.Style == CutStyle.Clean ? " (cortado)" : " (en trozos)"), hideFlags = HideFlags.DontSave };
            if (built.Vertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(built.Vertices);
            if (built.HasNormals) mesh.SetNormals(built.Normals);
            if (built.HasTangents) mesh.SetTangents(built.Tangents);
            if (built.HasColors) mesh.SetColors(built.Colors);
            for (int c = 0; c < built.Uvs.Length; c++)
            {
                if (built.Uvs[c] != null)
                {
                    mesh.SetUVs(c, built.Uvs[c]);
                }
            }

            mesh.bindposes = source.Bindposes;
            mesh.boneWeights = built.Weights.ToArray();
            mesh.subMeshCount = built.SubMeshes.Length;
            for (int s = 0; s < built.SubMeshes.Length; s++)
            {
                mesh.SetTriangles(built.SubMeshes[s], s, false);
            }

            mesh.bounds = source.Bounds;
            built.Result.Mesh = mesh;
            return built.Result;
        }

        /// <summary>El corte en sí: solo cuentas sobre datos ya leídos, sin tocar objetos de Unity (vale en cualquier hilo).</summary>
        /// <param name="spare">Uno cuya malla ya está creada, para usar sus listas; null para estrenarlas.</param>
        private static Built Compute(SourceData source, BoneData bones, DismemberPlan plan, Vector3 forwardInMesh, Built spare = null)
        {
            BoneWeight[] weights = source.Weights;
            Matrix4x4[] bindposes = source.Bindposes;
            if (bindposes.Length != bones.Count)
            {
                return null;
            }

            Vector3 BonePoint(int bone) => bindposes[bone].inverse.MultiplyPoint3x4(Vector3.zero);

            // ---- Los cortes, en el espacio de la malla.
            int planes = plan.Style == CutStyle.Clean ? DismemberPlan.AllJoints : Seamless(source, bones);
            var cuts = new List<Cut>();
            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                var joint = (CutJoint)j;
                if (!plan.Has(joint))
                {
                    continue;
                }

                int child = bones.Child[j];
                int stump = bones.Stump[j];
                if (child < 0 || stump < 0)
                {
                    continue;
                }

                int tipIndex = bones.Tip[j];
                Vector3 childPoint = BonePoint(child);
                Vector3 stumpPoint = BonePoint(stump);
                Vector3 tip = tipIndex >= 0 ? BonePoint(tipIndex) : childPoint + (childPoint - stumpPoint);
                Vector3 normal;
                Vector3 point;
                switch (joint)
                {
                    case CutJoint.Neck:
                        normal = childPoint - stumpPoint;
                        point = Vector3.Lerp(stumpPoint, childPoint, NeckHeight);
                        break;
                    case CutJoint.Waist:
                        normal = childPoint - stumpPoint; // Perpendicular a la columna, por el pecho (el tajo de siempre).
                        point = childPoint;
                        break;
                    default:
                        normal = tip - childPoint;
                        float along = joint is CutJoint.LeftShoulder or CutJoint.RightShoulder ? ShoulderOffset
                            : joint is CutJoint.LeftHip or CutJoint.RightHip ? HipOffset : 0f;
                        point = childPoint + (tip - childPoint) * along;
                        break;
                }

                if (normal.sqrMagnitude < 1e-12f)
                {
                    continue;
                }

                int stumpChildren = 0;
                foreach (int parent in bones.DirectParent)
                {
                    stumpChildren += parent == stump ? 1 : 0;
                }

                cuts.Add(new Cut
                {
                    Joint = joint,
                    Child = child,
                    Stump = stump,
                    StumpHasOneChild = stumpChildren <= 1,
                    Point = point,
                    Normal = normal.normalized,
                    Plane = (planes & (1 << j)) != 0,
                });
            }

            if (cuts.Count == 0)
            {
                return null;
            }

            // ---- Los trozos: 0 es el cuerpo (con la cadera); k + 1 lo que suelta el corte k.
            int pieceCount = cuts.Count + 1;
            var cutOfChild = new Dictionary<int, int>();
            for (int k = 0; k < cuts.Count; k++)
            {
                cutOfChild[cuts[k].Child] = k;
            }

            int boneCount = bones.Count;
            var pieceOfBone = new int[boneCount];
            for (int b = 0; b < boneCount; b++)
            {
                for (int t = b; t >= 0; t = bones.Parent[t])
                {
                    if (cutOfChild.TryGetValue(t, out int k))
                    {
                        pieceOfBone[b] = k + 1;
                        break;
                    }
                }
            }

            var parentPiece = new int[pieceCount];
            var rootBone = new int[pieceCount];
            rootBone[0] = Mathf.Max(bones.Hips, 0);
            for (int k = 0; k < cuts.Count; k++)
            {
                parentPiece[k + 1] = pieceOfBone[cuts[k].Stump];
                rootBone[k + 1] = cuts[k].Child;
            }

            // A qué hueso del trozo pasa cada hueso de otro trozo: al muñón si el otro cuelga de este, si no a su raíz.
            var remap = new int[pieceCount, boneCount];
            for (int owner = 0; owner < pieceCount; owner++)
            {
                for (int b = 0; b < boneCount; b++)
                {
                    int piece = pieceOfBone[b];
                    if (piece == owner)
                    {
                        remap[owner, b] = b;
                        continue;
                    }

                    int step = piece;
                    while (step != 0 && parentPiece[step] != owner)
                    {
                        step = parentPiece[step];
                    }

                    remap[owner, b] = step != 0 ? cuts[step - 1].Stump : rootBone[owner];
                }
            }

            BoneWeight Remap(BoneWeight w, int owner)
            {
                w.boneIndex0 = remap[owner, w.boneIndex0];
                w.boneIndex1 = remap[owner, w.boneIndex1];
                w.boneIndex2 = remap[owner, w.boneIndex2];
                w.boneIndex3 = remap[owner, w.boneIndex3];
                return w;
            }

            // ---- La malla de origen.
            Vector3[] vertices = source.Vertices;
            Vector3[] normals = source.Normals;
            Vector4[] tangents = source.Tangents;
            Color32[] colors = source.Colors;
            bool hasNormals = normals.Length == vertices.Length;
            bool hasTangents = tangents.Length == vertices.Length;
            bool hasColors = colors.Length == vertices.Length;
            List<Vector4>[] uvs = source.Uvs;

            RangeInt skinRange = source.Skin;
            RangeInt wholeUpper = source.WholeUpper;
            bool IsIn(RangeInt range, int v) => range.length > 0 && v >= range.start && v < range.end;

            // La piel (lo de debajo de la ropa, con la cabeza y las manos): en el borde de un corte, lo que no es piel es
            // ropa. Si no se sabe, todo piel.
            bool IsSkin(int v) => skinRange.length == 0 || IsIn(skinRange, v);

            // Los vértices repetidos por las costuras de UV o de normales cuentan como uno (misma posición).
            int[] welded = source.Welded;

            // ---- Por el plano: el corte que toca a cada vértice (el hueso que lo mueve es el que se suelta o el del muñón).
            var region = new int[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                region[v] = -1;
                if (IsIn(wholeUpper, v))
                {
                    continue; // La mochila no se corta: va entera con el pecho.
                }

                BoneWeight w = weights[v];
                int strongest = Strongest(w);
                float best = float.MaxValue;
                for (int k = 0; k < cuts.Count; k++)
                {
                    Cut cut = cuts[k];
                    bool near = cut.Plane && (strongest == cut.Child
                                || (strongest == cut.Stump && (cut.StumpHasOneChild || WeightOn(w, cut.Child) > 0f)));
                    float distance = Mathf.Abs(Vector3.Dot(vertices[v] - cut.Point, cut.Normal));
                    if (near && distance < best)
                    {
                        best = distance;
                        region[v] = k;
                    }
                }
            }

            float Distance(int v, int k) => Vector3.Dot(vertices[v] - cuts[k].Point, cuts[k].Normal);

            int waistPiece = -1;
            for (int k = 0; k < cuts.Count; k++)
            {
                waistPiece = cuts[k].Joint == CutJoint.Waist ? k + 1 : waistPiece;
            }

            // ---- La malla de salida.
            Built built = spare ?? new Built();
            built.Clear(source, hasNormals, hasTangents, hasColors);
            List<Vector3> outVertices = built.Vertices;
            List<Vector3> outNormals = built.Normals;
            List<Vector4> outTangents = built.Tangents;
            List<Color32> outColors = built.Colors;
            List<Vector4>[] outUvs = built.Uvs;
            List<BoneWeight> outWeights = built.Weights;
            List<bool> outSkin = built.Skin;

            // Para cada vértice de salida, un número que solo comparten los que están en el mismo sitio (lo que antes se
            // sacaba comparando posiciones en AddCaps): las copias, el de su vértice de origen soldado; los de las aristas
            // cortadas, uno por arista soldada y corte.
            List<int> outWelded = built.Welded;
            var edgeWelds = new Dictionary<long, int>();

            // La copia de cada vértice en cada trozo (-1: aún no hay): una tabla en vez de un diccionario, que en el
            // editor se notaba.
            int copyLength = vertices.Length * pieceCount;
            int[] copies = System.Buffers.ArrayPool<int>.Shared.Rent(copyLength);
            System.Array.Fill(copies, -1, 0, copyLength);
            var edgeVertices = new Dictionary<long, int>();
            List<int>[] subMeshes = built.SubMeshes;
            List<(int A, int B, int C, int Piece, int SubMesh)> triangleList = built.Triangles;

            Vector4 Uv(int channel, int v) => uvs[channel] != null ? uvs[channel][v] : Vector4.zero;

            int Copy(int v, int piece)
            {
                int slot = v * pieceCount + piece;
                int index = copies[slot];
                if (index >= 0)
                {
                    return index;
                }

                index = outVertices.Count;
                copies[slot] = index;
                outWelded.Add(welded[v]);
                outVertices.Add(vertices[v]);
                if (hasNormals) outNormals.Add(normals[v]);
                if (hasTangents) outTangents.Add(tangents[v]);
                if (hasColors) outColors.Add(colors[v]);
                for (int c = 0; c < outUvs.Length; c++)
                {
                    outUvs[c]?.Add(Uv(c, v));
                }

                outWeights.Add(Remap(weights[v], piece));
                outSkin.Add(IsSkin(v));
                return index;
            }

            // El vértice nuevo donde la arista cruza el plano del corte k: uno por arista y trozo. Se calcula siempre en
            // el mismo orden (por posición), así que el de una arista repetida por una costura cae justo en el mismo sitio.
            int EdgeVertex(int from, int to, int k, int piece)
            {
                bool forward = welded[from] < welded[to] || (welded[from] == welded[to] && from < to);
                int low = forward ? from : to;
                int high = forward ? to : from;
                long key = (((long)low * vertices.Length) + high) * 64 + piece;
                if (edgeVertices.TryGetValue(key, out int index))
                {
                    return index;
                }

                float lowDistance = Distance(low, k);
                float highDistance = Distance(high, k);
                float t = Mathf.Clamp01(lowDistance / (lowDistance - highDistance));
                index = outVertices.Count;
                edgeVertices[key] = index;
                long weldKey = (((long)welded[low] * vertices.Length) + welded[high]) * 64 + k;
                if (!edgeWelds.TryGetValue(weldKey, out int weld))
                {
                    weld = vertices.Length + edgeWelds.Count;
                    edgeWelds[weldKey] = weld;
                }

                outWelded.Add(weld);
                outVertices.Add(Vector3.Lerp(vertices[low], vertices[high], t));
                if (hasNormals) outNormals.Add(Vector3.Lerp(normals[low], normals[high], t).normalized);
                if (hasTangents) outTangents.Add(Vector4.Lerp(tangents[low], tangents[high], t));
                if (hasColors) outColors.Add(Color32.Lerp(colors[low], colors[high], t));
                for (int c = 0; c < outUvs.Length; c++)
                {
                    outUvs[c]?.Add(Vector4.Lerp(Uv(c, low), Uv(c, high), t));
                }

                outWeights.Add(Remap(weights[t < 0.5f ? low : high], piece));
                outSkin.Add(IsSkin(low) && IsSkin(high));
                return index;
            }


            var score = new float[pieceCount];
            System.Span<int> corners = stackalloc int[3];
            System.Span<int> polygon = stackalloc int[4];
            for (int s = 0; s < source.Triangles.Length; s++)
            {
                int[] triangles = source.Triangles[s];
                List<int> outTriangles = subMeshes[s];

                void Emit(int a, int b, int c, int piece)
                {
                    outTriangles.Add(a);
                    outTriangles.Add(b);
                    outTriangles.Add(c);
                    triangleList.Add((a, b, c, piece, s));
                }

                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    corners[0] = triangles[t];
                    corners[1] = triangles[t + 1];
                    corners[2] = triangles[t + 2];

                    // El corte que toca al triángulo: el de más vértices suyos.
                    int k = -1;
                    int bestVotes = 0;
                    for (int i = 0; i < 3; i++)
                    {
                        int candidate = region[corners[i]];
                        if (candidate < 0)
                        {
                            continue;
                        }

                        int votes = 0;
                        for (int n = 0; n < 3; n++)
                        {
                            votes += region[corners[n]] == candidate ? 1 : 0;
                        }

                        if (votes > bestVotes)
                        {
                            bestVotes = votes;
                            k = candidate;
                        }
                    }

                    int piece;
                    if (k >= 0)
                    {
                        float d0 = Distance(corners[0], k);
                        float d1 = Distance(corners[1], k);
                        float d2 = Distance(corners[2], k);
                        int childPiece = k + 1;
                        int stumpPiece = parentPiece[k + 1];
                        float most = Mathf.Max(d0, Mathf.Max(d1, d2));
                        float least = Mathf.Min(d0, Mathf.Min(d1, d2));
                        if (most > Epsilon && least < -Epsilon)
                        {
                            // Cruza el plano: cada lado se queda con su parte, recta en el plano.
                            for (int side = 0; side < 2; side++)
                            {
                                float sign = side == 0 ? 1f : -1f;
                                int owner = side == 0 ? childPiece : stumpPiece;
                                int count = 0;
                                for (int i = 0; i < 3; i++)
                                {
                                    int from = corners[i];
                                    int to = corners[(i + 1) % 3];
                                    float fromDistance = Distance(from, k) * sign;
                                    float toDistance = Distance(to, k) * sign;
                                    if (fromDistance >= 0f)
                                    {
                                        polygon[count++] = Copy(from, owner);
                                    }

                                    if ((fromDistance > 0f && toDistance < 0f) || (fromDistance < 0f && toDistance > 0f))
                                    {
                                        polygon[count++] = EdgeVertex(from, to, k, owner);
                                    }
                                }

                                for (int i = 1; i + 1 < count; i++)
                                {
                                    Emit(polygon[0], polygon[i], polygon[i + 1], owner);
                                }
                            }

                            continue;
                        }

                        piece = d0 + d1 + d2 >= 0f ? childPiece : stumpPiece;
                    }
                    else if (waistPiece > 0 && IsIn(wholeUpper, corners[0]) && IsIn(wholeUpper, corners[1]) && IsIn(wholeUpper, corners[2]))
                    {
                        piece = pieceOfBone[cuts[waistPiece - 1].Child];
                    }
                    else
                    {
                        // Entero con el trozo que más lo mueve.
                        System.Array.Clear(score, 0, score.Length);
                        for (int i = 0; i < 3; i++)
                        {
                            BoneWeight w = weights[corners[i]];
                            score[pieceOfBone[w.boneIndex0]] += w.weight0;
                            score[pieceOfBone[w.boneIndex1]] += w.weight1;
                            score[pieceOfBone[w.boneIndex2]] += w.weight2;
                            score[pieceOfBone[w.boneIndex3]] += w.weight3;
                        }

                        piece = 0;
                        for (int p = 1; p < pieceCount; p++)
                        {
                            piece = score[p] > score[piece] ? p : piece;
                        }
                    }

                    Emit(Copy(corners[0], piece), Copy(corners[1], piece), Copy(corners[2], piece), piece);
                }
            }

            System.Buffers.ArrayPool<int>.Shared.Return(copies);

            var result = new CutMesh();
            AddCaps(result.Caps, cuts, parentPiece, plan.Style, forwardInMesh, outVertices, outNormals, outTangents,
                outColors, outUvs, outWeights, outSkin, subMeshes, triangleList, hasNormals, hasTangents, hasColors, outWelded.ToArray(), vertices.Length + edgeWelds.Count);


            AddInkDistances(result.Caps, cuts, parentPiece, pieceOfBone, outVertices, outWeights, triangleList, outUvs, built.Ink);
            built.Result = result;
            return built;
        }

        /// <summary>
        /// La tinta de la Muerte en un cuerpo desmembrado no sale de un punto (los trozos salen volando y no les llegaría,
        /// y cambiarían de golpe al gris al final) sino de los cortes de cada trozo: cada vértice lleva en la UV3.x lo
        /// lejos que está (en la pose de reposo) de la tapa más cercana de su trozo, y el shader abre la mancha desde ahí
        /// (ver CrowdGreyTouch). Como va en la malla, la mancha viaja con cada trozo, igual que la del sombrero.
        /// Las tapas quedan a 0 (el shader las pinta aparte). A un trozo que se ha quedado sin tapa (el borde de su corte no
        /// se cierra, ver <see cref="AddCaps"/>) se le mide desde el punto de su corte: a 0 entero, el shader lo tomaba todo
        /// por la raya del tajo y el trozo, o el cuerpo, se encendía de golpe con su destello.
        /// En la UV3.y va el trozo, también en las tapas: con una explosión, cada uno salta entero (ver <see cref="PieceOf"/>).
        /// </summary>
        private static void AddInkDistances(List<CutCap> caps, List<Cut> cuts, int[] parentPiece, int[] pieceOfBone, List<Vector3> vertices,
            List<BoneWeight> weights, List<(int A, int B, int C, int Piece, int SubMesh)> triangles, List<Vector4>[] uvs, List<Vector4> distances)
        {
            var piece = new int[vertices.Count];
            for (int i = 0; i < piece.Length; i++)
            {
                piece[i] = -1;
            }

            foreach (var t in triangles)
            {
                piece[t.A] = t.Piece;
                piece[t.B] = t.Piece;
                piece[t.C] = t.Piece;
            }

            var capped = new bool[parentPiece.Length];
            foreach (CutCap cap in caps)
            {
                capped[cap.Piece] = true;
            }

            for (int v = 0; v < vertices.Count; v++)
            {
                float best = float.MaxValue;
                if (piece[v] >= 0)
                {
                    foreach (CutCap cap in caps)
                    {
                        if (cap.Piece != piece[v])
                        {
                            continue;
                        }

                        // Distancia al disco de la tapa: a su plano y, por fuera de su borde, también de lado.
                        Vector3 offset = vertices[v] - cap.Center;
                        float along = Vector3.Dot(offset, cap.Outward);
                        float radius = Mathf.Max(cap.Right.magnitude, cap.Front.magnitude);
                        float aside = Mathf.Max(0f, (offset - cap.Outward * along).magnitude - radius);
                        best = Mathf.Min(best, Mathf.Sqrt(along * along + aside * aside));
                    }

                    // Sin tapa: el punto del corte que lo suelta o de los que han soltado algo de él.
                    for (int k = 0; k < cuts.Count && !capped[piece[v]]; k++)
                    {
                        if (piece[v] == k + 1 || piece[v] == parentPiece[k + 1])
                        {
                            best = Mathf.Min(best, Vector3.Distance(vertices[v], cuts[k].Point));
                        }
                    }
                }

                // Un vértice solo lleva huesos de su trozo, así que cualquiera de ellos lo dice.
                distances.Add(new Vector4(best < float.MaxValue ? best : 0f, NumberOf(pieceOfBone[weights[v].boneIndex0], cuts), 0f, 0f));
            }

            uvs[3] = distances;
        }

        /// <summary>
        /// Las articulaciones (un bit por <see cref="CutJoint"/>) en las que lo que se suelta no comparte ningún punto con
        /// el resto del cuerpo: son piezas aparte, metidas una en otra. Al desgarrarlas por entre los triángulos no se abre
        /// ningún borde que tapar, y se quedaban sin hueso ni carne. Se mira una vez por cuerpo.
        /// </summary>
        private static int Seamless(SourceData source, BoneData bones)
        {
            if (source.Seamless >= 0)
            {
                return source.Seamless;
            }

            // Lo que se lleva cada articulación (un bit por cada una de la que cuelga el hueso).
            var under = new int[bones.Count];
            for (int b = 0; b < under.Length; b++)
            {
                for (int t = b; t >= 0; t = bones.Parent[t])
                {
                    for (int j = 0; j < DismemberPlan.JointCount; j++)
                    {
                        under[b] |= bones.Child[j] == t ? 1 << j : 0;
                    }
                }
            }

            var loose = new int[source.Vertices.Length]; // Por punto soldado: con qué articulaciones se suelta algún triángulo suyo...
            var kept = new int[source.Vertices.Length]; // ...y con cuáles se queda alguno.
            foreach (int[] triangles in source.Triangles)
            {
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    int goes = 0;
                    for (int j = 0; j < DismemberPlan.JointCount; j++)
                    {
                        float weight = 0f;
                        for (int i = 0; i < 3; i++)
                        {
                            BoneWeight w = source.Weights[triangles[t + i]];
                            weight += ((under[w.boneIndex0] >> j) & 1) * w.weight0 + ((under[w.boneIndex1] >> j) & 1) * w.weight1
                                      + ((under[w.boneIndex2] >> j) & 1) * w.weight2 + ((under[w.boneIndex3] >> j) & 1) * w.weight3;
                        }

                        goes |= weight > 1.5f ? 1 << j : 0;
                    }

                    for (int i = 0; i < 3; i++)
                    {
                        int point = source.Welded[triangles[t + i]];
                        loose[point] |= goes;
                        kept[point] |= ~goes;
                    }
                }
            }

            int seams = 0;
            for (int v = 0; v < loose.Length; v++)
            {
                seams |= loose[v] & kept[v];
            }

            return source.Seamless = DismemberPlan.AllJoints & ~seams;
        }

        private static int Strongest(BoneWeight w)
        {
            int bone = w.boneIndex0;
            float weight = w.weight0;
            if (w.weight1 > weight) { bone = w.boneIndex1; weight = w.weight1; }
            if (w.weight2 > weight) { bone = w.boneIndex2; weight = w.weight2; }
            if (w.weight3 > weight) { bone = w.boneIndex3; }
            return bone;
        }

        private static float WeightOn(BoneWeight w, int bone) =>
            (w.boneIndex0 == bone ? w.weight0 : 0f) + (w.boneIndex1 == bone ? w.weight1 : 0f)
            + (w.boneIndex2 == bone ? w.weight2 : 0f) + (w.boneIndex3 == bone ? w.weight3 : 0f);

        private struct Loop
        {
            public List<int> Rim; // Vértices de salida, en el sentido del borde.
            public int Piece;
            public int Other;
            public int Cut;       // Índice en los cortes, o -1.
            public bool ChildSide;
            public Vector3 Center;
            public Vector3 Normal;
            public float Area;
            public int SubMesh;
            public int Kind; // 0: la piel; 1: una prenda con el cuerpo dentro; 2: maciza (pelo, bufanda, botones).
        }

        /// <summary>
        /// Cierra cada trozo por donde se ha separado de los demás. Las aristas que en la malla entera unían dos trozos
        /// quedan abiertas: se encadenan en lazos y cada lazo se tapa con un abanico desde su centro, con la normal hacia
        /// fuera (el giro sale del de la malla) y pegado a los huesos del borde, así que la tapa va con el trozo. Los bordes
        /// que ya estaban abiertos en la malla (bajos de la ropa) no se tocan. En limpio, por un corte asoman varias prendas y
        /// sus tapas quedarían en el mismo plano, peleándose: la que cae entera dentro de otra no se pone y las demás van
        /// escalonadas (<see cref="LayerStep"/>), con el cuerpo delante y lo macizo (pelo, bufanda, botones) detrás.
        /// Las faldas van con las dos piernas y su borde sale en varios trozos que no acaban de tocarse (cada corte tiene su
        /// plano): si un lado de un corte se queda sin tapa, se empalman sus trozos (<c>Join</c>).
        /// </summary>
        private static void AddCaps(List<CutCap> capsOut, List<Cut> cuts, int[] parentPiece, CutStyle style, Vector3 forwardInMesh,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Color32> colors, List<Vector4>[] uvs,
            List<BoneWeight> weights, List<bool> skin, List<int>[] subMeshes, List<(int A, int B, int C, int Piece, int SubMesh)> triangles,
            bool hasNormals, bool hasTangents, bool hasColors, int[] welded, int weldCount)
        {
            long Edge(int from, int to) => ((long)welded[from] << 32) | (uint)welded[to];

            // Los trozos que tocan cada punto (soldado). Una arista solo puede ser del borde de un corte si sus dos puntos
            // los tocan dos trozos o más: el resto (casi todas) ni se miran.
            var pieces = new int[weldCount];
            foreach ((int a, int b, int c, int piece, int _) in triangles)
            {
                int bit = 1 << piece;
                pieces[welded[a]] |= bit;
                pieces[welded[b]] |= bit;
                pieces[welded[c]] |= bit;
            }

            bool Shared(int v)
            {
                int mask = pieces[welded[v]];
                return (mask & (mask - 1)) != 0;
            }

            // Cada arista con su sentido y los trozos que la usan así (un bit por trozo).
            var owners = new Dictionary<long, int>();
            void Use(int from, int to, int piece)
            {
                if (welded[from] != welded[to] && Shared(from) && Shared(to))
                {
                    long key = Edge(from, to);
                    owners.TryGetValue(key, out int mask);
                    owners[key] = mask | (1 << piece);
                }
            }

            foreach ((int a, int b, int c, int piece, int _) in triangles)
            {
                Use(a, b, piece);
                Use(b, c, piece);
                Use(c, a, piece);
            }

            // Arista del corte: la de al lado (la misma al revés) existe, pero es de otro trozo.
            var cutsOf = new Dictionary<int, List<(int From, int To, int SubMesh, int Other)>>();
            void Check(int from, int to, int piece, int subMesh)
            {
                if (welded[from] == welded[to] || !Shared(from) || !Shared(to)
                    || !owners.TryGetValue(Edge(to, from), out int other) || (other & (1 << piece)) != 0)
                {
                    return;
                }

                // Si linda con varios, el trozo del que cuelga o que cuelga de él.
                int neighbor = -1;
                for (int p = 0; p < 32 && neighbor < 0; p++)
                {
                    bool joined = p < parentPiece.Length && (parentPiece[piece] == p || parentPiece[p] == piece) && p != piece;
                    neighbor = (other & (1 << p)) != 0 && joined ? p : -1;
                }

                for (int p = 0; p < 32 && neighbor < 0; p++)
                {
                    neighbor = (other & (1 << p)) != 0 ? p : -1;
                }

                if (!cutsOf.TryGetValue(piece, out List<(int, int, int, int)> list))
                {
                    list = new List<(int, int, int, int)>();
                    cutsOf[piece] = list;
                }

                list.Add((from, to, subMesh, neighbor));
            }

            foreach ((int a, int b, int c, int piece, int subMesh) in triangles)
            {
                Check(a, b, piece, subMesh);
                Check(b, c, piece, subMesh);
                Check(c, a, piece, subMesh);
            }

            // Los lazos.
            var loops = new List<Loop>();
            foreach (KeyValuePair<int, List<(int From, int To, int SubMesh, int Other)>> pair in cutsOf)
            {
                int piece = pair.Key;
                List<(int From, int To, int SubMesh, int Other)> edges = pair.Value;
                var startingAt = new Dictionary<int, List<int>>();
                for (int e = 0; e < edges.Count; e++)
                {
                    int key = welded[edges[e].From];
                    if (!startingAt.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>(1);
                        startingAt[key] = list;
                    }

                    list.Add(e);
                }

                var arcs = new List<List<int>>(); // Los bordes que no se cierran, por sus aristas.
                int covered = 0; // Los trozos con los que linda alguna tapa de este.
                var used = new bool[edges.Count];
                for (int first = 0; first < edges.Count; first++)
                {
                    if (used[first])
                    {
                        continue;
                    }

                    var rim = new List<int>();
                    var arc = new List<int>();
                    var votes = new Dictionary<int, int>();
                    int current = first;
                    bool closed = false;
                    while (true)
                    {
                        used[current] = true;
                        rim.Add(edges[current].From);
                        arc.Add(current);
                        votes.TryGetValue(edges[current].Other, out int vote);
                        votes[edges[current].Other] = vote + 1;
                        int end = welded[edges[current].To];
                        if (end == welded[edges[first].From])
                        {
                            closed = true;
                            break;
                        }

                        int next = -1;
                        if (startingAt.TryGetValue(end, out List<int> candidates))
                        {
                            foreach (int candidate in candidates)
                            {
                                if (!used[candidate])
                                {
                                    next = candidate;
                                    break;
                                }
                            }
                        }

                        if (next < 0)
                        {
                            break;
                        }

                        current = next;
                    }

                    if (!closed || rim.Count < 3)
                    {
                        arcs.Add(arc); // Un borde que no se cierra no se tapa (un abanico así haría caras raras), salvo si falta.
                        continue;
                    }

                    AddLoop(rim, votes, edges[first].SubMesh, -1);
                }

                for (int k = 0; k < cuts.Count; k++)
                {
                    int target = piece == k + 1 ? parentPiece[k + 1] : piece == parentPiece[k + 1] ? k + 1 : -1;
                    if (target >= 0 && (covered & (1 << target)) == 0)
                    {
                        Join(target);
                    }
                }

                // Empalma los bordes abiertos, cada uno con el que empieza más cerca de donde acaba, desde el más largo de los
                // que lindan con ese trozo hasta volver al principio. Si para cerrarlo hay que inventarse demasiado, nada.
                void Join(int target)
                {
                    float Length(List<int> path)
                    {
                        float length = 0f;
                        foreach (int e in path)
                        {
                            length += Vector3.Distance(vertices[edges[e].From], vertices[edges[e].To]);
                        }

                        return length;
                    }

                    int start = -1;
                    float longest = 0f;
                    for (int i = 0; i < arcs.Count; i++)
                    {
                        float length = Length(arcs[i]);
                        if (length > longest && arcs[i].Exists(e => edges[e].Other == target))
                        {
                            longest = length;
                            start = i;
                        }
                    }

                    if (start < 0)
                    {
                        return;
                    }

                    var rim = new List<int>();
                    var votes = new Dictionary<int, int>();
                    var taken = new bool[arcs.Count];
                    Vector3 origin = vertices[edges[arcs[start][0]].From];
                    float drawn = 0f;
                    float bridged = 0f;
                    int at = start;
                    while (at >= 0)
                    {
                        taken[at] = true;
                        drawn += Length(arcs[at]);
                        foreach (int e in arcs[at])
                        {
                            rim.Add(edges[e].From);
                            votes.TryGetValue(edges[e].Other, out int vote);
                            votes[edges[e].Other] = vote + 1;
                        }

                        int last = edges[arcs[at][arcs[at].Count - 1]].To;
                        Vector3 end = vertices[last];
                        float gap = Vector3.Distance(end, origin);
                        at = -1;
                        for (int i = 0; i < arcs.Count; i++)
                        {
                            float distance = taken[i] ? float.MaxValue : Vector3.Distance(end, vertices[edges[arcs[i][0]].From]);
                            if (distance < gap)
                            {
                                gap = distance;
                                at = i;
                            }
                        }

                        bridged += gap;
                        if (gap > longest * 1e-3f)
                        {
                            rim.Add(last);
                        }
                    }

                    if (rim.Count >= 3 && bridged < drawn * JoinMax)
                    {
                        AddLoop(rim, votes, edges[arcs[start][0]].SubMesh, target);
                        for (int i = arcs.Count - 1; i >= 0; i--)
                        {
                            if (taken[i])
                            {
                                arcs.RemoveAt(i);
                            }
                        }
                    }
                }

                // Un borde cerrado, con el trozo con el que linda: el que se dice o, si no, con el que más.
                void AddLoop(List<int> rim, Dictionary<int, int> votes, int subMesh, int other)
                {
                    Vector3 center = Vector3.zero;
                    foreach (int v in rim)
                    {
                        center += vertices[v];
                    }

                    center /= rim.Count;
                    Vector3 normal = Vector3.zero;
                    for (int i = 0; i < rim.Count; i++)
                    {
                        normal += Vector3.Cross(vertices[rim[(i + 1) % rim.Count]] - center, vertices[rim[i]] - center);
                    }

                    float area = normal.magnitude * 0.5f;
                    if (area < 1e-12f)
                    {
                        return;
                    }

                    int bestVotes = other >= 0 ? int.MaxValue : 0;
                    foreach (KeyValuePair<int, int> vote in votes)
                    {
                        covered |= vote.Key >= 0 ? 1 << vote.Key : 0;
                        if (vote.Value > bestVotes)
                        {
                            bestVotes = vote.Value;
                            other = vote.Key;
                        }
                    }

                    int cut = -1;
                    bool childSide = false;
                    for (int k = 0; k < cuts.Count && cut < 0; k++)
                    {
                        if (piece == k + 1 && other == parentPiece[k + 1])
                        {
                            cut = k;
                            childSide = true;
                        }
                        else if (other == k + 1 && piece == parentPiece[k + 1])
                        {
                            cut = k;
                        }
                    }

                    loops.Add(new Loop
                    {
                        Rim = rim,
                        Piece = piece,
                        Other = other,
                        Cut = cut,
                        ChildSide = childSide,
                        Center = center,
                        Normal = normal.normalized,
                        Area = area,
                        SubMesh = subMesh,
                        Kind = uvs[0] == null || rim.TrueForAll(v => skin[v]) ? 0 : CrowdCapShapes.HasBody(uvs[0][rim[0]].x) ? 1 : 2,
                    });
                }
            }

            // El cuerpo antes que lo macizo y, de cada clase, los más grandes primero: el primero de cada corte es el que lleva
            // el hueso. La piel (el cuello, una muñeca) va delante de la prenda que la rodea.
            loops.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : b.Area.CompareTo(a.Area));
            var accepted = new List<(Loop Loop, List<Vector2> Points, int Layer)>();
            foreach (Loop loop in loops)
            {
                bool inside = false;
                bool primary = loop.Cut >= 0;
                bool flat = loop.Cut >= 0 ? cuts[loop.Cut].Plane : style == CutStyle.Clean;
                int layer = 0;
                bool solid = false;
                List<Vector2> points = null;
                if (flat && loop.Cut >= 0)
                {
                    // En los mismos ejes todos los de un corte, para poder compararlos.
                    Vector3 up = cuts[loop.Cut].Normal;
                    Vector3 across = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    Vector3 along = Vector3.Cross(up, across);
                    Vector3 origin = cuts[loop.Cut].Point;
                    points = loop.Rim.ConvertAll(v => new Vector2(Vector3.Dot(vertices[v] - origin, across), Vector3.Dot(vertices[v] - origin, along)));
                }

                foreach ((Loop other, List<Vector2> otherPoints, int otherLayer) in accepted)
                {
                    if (other.Piece != loop.Piece || other.Cut != loop.Cut || other.Other != loop.Other)
                    {
                        continue;
                    }

                    primary = false; // Ya hay uno que manda más en ese lado de ese corte.
                    if (points != null && otherPoints != null)
                    {
                        inside |= CrowdCapShapes.Contains(otherPoints, points);
                        if (otherLayer >= layer && CrowdCapShapes.Bounds(otherPoints).Overlaps(CrowdCapShapes.Bounds(points)))
                        {
                            layer = otherLayer + 1;
                        }

                        // Maciza si ya hay cuerpo en ese corte: el cuello de un jersey alrededor del cuello, un botón.
                        solid |= loop.Kind == 2 || (other.Kind == 0 && CrowdCapShapes.Contains(points, otherPoints));
                        continue;
                    }

                    float radius = Mathf.Sqrt(other.Area / Mathf.PI);
                    inside |= (loop.Center - other.Center).magnitude < radius * 0.8f && Mathf.Abs(Vector3.Dot(loop.Normal, other.Normal)) > 0.7f;
                }

                if (inside && flat)
                {
                    continue;
                }

                accepted.Add((loop, points, layer));
                AddCap(loop, primary, layer, solid ? points : null, capsOut, cuts, forwardInMesh, vertices, normals, tangents, colors, uvs, weights, skin,
                    subMeshes, hasNormals, hasTangents, hasColors);
            }
        }

        /// <summary>Lo que se mete hacia dentro cada tapa respecto a la que tiene delante, en semiejes de su corte.</summary>
        private const float LayerStep = 0.008f;

        /// <param name="layer">Cuántas tapas del mismo corte tiene delante.</param>
        /// <param name="solid">El contorno en el plano del corte si es maciza (se rellena de su color), o null si lleva carne.</param>
        private static void AddCap(Loop loop, bool primary, int layer, List<Vector2> solid, List<CutCap> capsOut, List<Cut> cuts, Vector3 forwardInMesh,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Color32> colors, List<Vector4>[] uvs,
            List<BoneWeight> weights, List<bool> skin, List<int>[] subMeshes, bool hasNormals, bool hasTangents, bool hasColors)
        {
            List<int> rim = loop.Rim;
            Vector3 normal = loop.Normal;
            bool torso = loop.Cut >= 0 && cuts[loop.Cut].Joint == CutJoint.Waist;

            // Ejes de la tapa en su plano. En el torso, la derecha y el frente del cuerpo (los mismos en las dos mitades,
            // como la sección del tajo: la columna detrás); en un miembro, cualquiera.
            Vector3 axisU;
            Vector3 axisV;
            if (torso)
            {
                Vector3 up = cuts[loop.Cut].Normal;
                Vector3 front = Vector3.ProjectOnPlane(forwardInMesh, up);
                front = front.sqrMagnitude > 1e-8f ? front.normalized : Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                axisV = front;
                axisU = Vector3.Cross(up, front);
            }
            else
            {
                axisU = Vector3.ProjectOnPlane(vertices[rim[0]] - loop.Center, normal);
                axisU = axisU.sqrMagnitude > 1e-12f ? axisU.normalized : Vector3.Cross(normal, Vector3.up).normalized;
                axisV = Vector3.Cross(normal, axisU);
            }

            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            foreach (int v in rim)
            {
                Vector3 offset = vertices[v] - loop.Center;
                float u = Vector3.Dot(offset, axisU);
                float w = Vector3.Dot(offset, axisV);
                minU = Mathf.Min(minU, u);
                maxU = Mathf.Max(maxU, u);
                minV = Mathf.Min(minV, w);
                maxV = Mathf.Max(maxV, w);
            }

            // En el torso el centro es el del rectángulo que lo encierra (la sección va de -1 a 1 de lado a lado).
            Vector3 center = torso
                ? loop.Center + axisU * (0.5f * (minU + maxU)) + axisV * (0.5f * (minV + maxV))
                : loop.Center;
            float halfU = torso ? Mathf.Max(0.5f * (maxU - minU), 1e-5f) : Mathf.Max(Mathf.Abs(minU), Mathf.Abs(maxU));
            float halfV = torso ? Mathf.Max(0.5f * (maxV - minV), 1e-5f) : Mathf.Max(Mathf.Abs(minV), Mathf.Abs(maxV));

            Vector2 Section(int v)
            {
                Vector3 offset = vertices[v] - center;
                var p = new Vector2(Vector3.Dot(offset, axisU), Vector3.Dot(offset, axisV));
                if (torso)
                {
                    return new Vector2(p.x / halfU, p.y / halfV);
                }

                return p.sqrMagnitude > 1e-12f ? p.normalized : Vector2.zero; // El borde de un miembro, a 1 del centro.
            }

            // El hueso que mueve la tapa: el del corte de ese lado o, si no, el que más mueve el borde.
            int bone;
            if (loop.Cut >= 0)
            {
                bone = loop.ChildSide ? cuts[loop.Cut].Child : cuts[loop.Cut].Stump;
            }
            else
            {
                bone = Strongest(weights[rim[0]]);
            }

            var rigid = new BoneWeight { boneIndex0 = bone, weight0 = 1f };
            float offsetX = torso ? TorsoCapOffset : LimbCapOffset;
            List<int> outTriangles = subMeshes[loop.SubMesh];
            float reach = primary || loop.Cut < 0 ? 0f : CutReach(capsOut, cuts[loop.Cut].Joint, loop.ChildSide, Mathf.Max(halfU, halfV));
            Vector3 shift = -normal * (reach * LayerStep * layer);

            void Add(Vector3 position, int from, bool rimVertex, Vector2 section, float cloth)
            {
                vertices.Add(position + shift);
                if (hasNormals) normals.Add(normal);
                if (hasTangents) tangents.Add(tangents[from]);
                if (hasColors) colors.Add(colors[from]);
                for (int c = 0; c < uvs.Length; c++)
                {
                    if (uvs[c] == null)
                    {
                        continue;
                    }

                    uvs[c].Add(c == 0 ? new Vector4(offsetX + section.x, section.y, 0f, 0f)
                        : c == 1 ? new Vector4(rimVertex ? 1f : 0f, cloth, 0f, 0f)
                        : uvs[c][from]);
                }

                weights.Add(rimVertex ? weights[from] : rigid);
                skin.Add(true);
            }

            for (int i = 0; i < rim.Count && solid == null; i++)
            {
                int a = rim[i];
                int b = rim[(i + 1) % rim.Count];

                // Si el borde es ropa, la tapa lleva su prenda en la UV1 (1 + su columna del atlas): el shader pinta de
                // ese color la franja de fuera. Cada triángulo del abanico va con sus propios vértices para no mezclarlas.
                float cloth = skin[a] || uvs[0] == null ? 0f : 1f + Mathf.Clamp01(uvs[0][a].x);
                int start = vertices.Count;
                Add(center, a, false, Vector2.zero, cloth);
                Add(vertices[b], b, true, Section(b), cloth);
                Add(vertices[a], a, true, Section(a), cloth);
                outTriangles.Add(start);
                outTriangles.Add(start + 1);
                outTriangles.Add(start + 2);
            }

            if (solid != null)
            {
                int first = vertices.Count;
                foreach (int v in rim)
                {
                    Add(vertices[v], v, true, Vector2.zero, uvs[0] == null ? 0f : 1f + Mathf.Clamp01(uvs[0][v].x));
                }

                var filled = new List<int>();
                CrowdCapShapes.Triangulate(solid, filled);
                for (int i = 0; i + 2 < filled.Count; i += 3)
                {
                    outTriangles.Add(first + filled[i]); // Al revés que el borde, como el abanico.
                    outTriangles.Add(first + filled[i + 2]);
                    outTriangles.Add(first + filled[i + 1]);
                }
            }

            capsOut.Add(new CutCap
            {
                Joint = loop.Cut >= 0 ? (int)cuts[loop.Cut].Joint : -1,
                ChildSide = loop.ChildSide,
                Primary = primary,
                Bone = bone,
                Piece = loop.Piece,
                Number = NumberOf(loop.Piece, cuts),
                Center = center,
                Right = axisU * halfU,
                Front = axisV * halfV,
                Outward = normal,
            });
        }

        /// <summary>El tamaño de un corte: el semieje mayor de su tapa principal o, si aún no está, el de esta.</summary>
        private static float CutReach(List<CutCap> caps, CutJoint joint, bool childSide, float own)
        {
            foreach (CutCap cap in caps)
            {
                if (cap.Primary && cap.Joint == (int)joint && cap.ChildSide == childSide)
                {
                    return Mathf.Max(cap.Right.magnitude, cap.Front.magnitude);
                }
            }

            return own;
        }
    }
}
