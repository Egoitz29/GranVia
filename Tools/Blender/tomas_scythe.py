"""
Las tomas de la guadaña: sacarla (ScytheDraw), lanzarla (ScytheThrow) y recogerla (ScytheCatch). Las reproduce ScytheRig, que da
el tajo por código (ScytheMotion).

    crear     Monta las tomas con los números de aquí sobre las manos de GuadanaConManos.blend, que no se toca, y las guarda en
              ScytheTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_scythe.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/ScytheTomas.blend --python Tools/Blender/tomas_scythe.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py. Si se cambian
las manos en GuadanaConManos.blend (o el reposo en ScytheMotion), hay que volver a crear y exportar.
"""

import math
import os
import sys

import numpy as np
from mathutils import Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import DEDOS, PULGAR, Camino, Curva, Golpe, Recorrido, Suave, Toma, cam, main, muelle, paso  # noqa: E402

ARMA = "Scythe"
REPOSO = "Pose_Scythe"
PIEZAS = ()
MANOS = os.path.join(HERE, "GuadanaConManos.blend")
GIROS = {"R": "Giro_Scythe_HandR", "L": "Giro_Scythe_HandL"}
COSTADO = {"R": (0.24, -0.62, 0.02), "L": (-0.30, -0.62, 0.10)}  # De dónde viene cada antebrazo al segar (cámara de brazos).
CODO_FUERA = (-0.58, -0.42, 0.02)  # El izquierdo, cuando la guadaña ya ha cruzado: tira hacia atrás y se abre.
AGARRE = {"R": 0.352, "L": -0.008}  # A qué altura del mástil va cada mano (rightGrip y leftGrip de ScytheMotion).


def giro(eje, grados):
    return Matrix.Rotation(math.radians(grados), 4, eje)


def postura(lugar, mastil, hoja):
    """La guadaña con la mano izquierda en lugar, el mástil hacia mastil y la hoja saliendo hacia hoja (cámara de brazos)."""
    z = cam(*mastil).normalized()
    x = -cam(*hoja)
    x = (x - z * x.dot(z)).normalized()
    m = Matrix((x, z.cross(x), z)).transposed().to_4x4()
    m.translation = cam(*lugar)
    return m


class Guadana(Toma):
    """Lo común: hacia dónde va el mástil y dónde lo coge cada mano, en reposo y en el mundo."""

    def preparar(self):
        e = self.e
        ejes = e.mundo0[e.cuerpo].to_3x3().normalized()
        self.mastil, self.normal = ejes @ Vector((0, 0, 1)), ejes @ Vector((0, 1, 0))  # Hacia la hoja; perpendicular a la hoja.
        self.agarre = {lado: e.mundo0[e.cuerpo] @ Vector((0, 0, alto)) for lado, alto in AGARRE.items()}
        self.quieta = ejes.to_4x4()
        self.quieta.translation = e.mundo0[e.cuerpo].translation

    def resbala(self, lado, t):
        """Lo que esa mano se ha corrido por el mástil, hacia la hoja (metros)."""
        return 0.0

    def sitio(self, lado, t):
        """Hacia dónde va el mástil y por dónde lo coge esa mano."""
        m = self.mueve(t)
        eje = (m.to_3x3() @ self.mastil).normalized()
        return m, eje, m @ self.agarre[lado] + eje * self.resbala(lado, t)

    def rodea(self, lado, t, codo):
        """Cuánto gira esa mano alrededor del mástil (grados) para que el antebrazo le venga de codo."""
        m, eje, punto = self.sitio(lado, t)

        def de_frente(v):
            return (v - eje * v.dot(eje)).normalized()

        antes, ahora = de_frente(m.to_3x3() @ (self.agarre[lado] - self.codo_en_reposo[lado])), de_frente(punto - codo)
        return math.degrees(math.atan2(antes.cross(ahora).dot(eje), antes.dot(ahora)))

    def rodeando(self, lado, t, grados):
        """La palma en el mástil, girada esos grados a su alrededor."""
        m, eje, punto = self.sitio(lado, t)
        return Matrix.Translation(punto) @ giro(eje, grados) @ Matrix.Translation(-(m @ self.agarre[lado])) @ m @ self.e.palma0[lado]

    @property
    def codo_en_reposo(self):
        return {lado: self.e.palma0[lado].translation - (self.e.manos[lado].mundo("Arm").to_3x3() @ Vector((0, 1, 0))) * self.e.manos[lado].antebrazo for lado in "RL"}


class Golpeada:
    """
    Cae por su curva hasta el golpe; ahí pierde de golpe parte de la velocidad (se queda con queda) y se asienta como un muelle
    en cogida, que se deshace hasta el reposo (0) cuando lo dice vuelve.
    """

    def __init__(self, caida, golpe, cogida, queda, vuelve, hz=2.6, freno=0.5):
        self.caida, self.golpe, self.cogida, self.vuelve, self.hz, self.freno = caida, golpe, np.array(cogida, float), vuelve, hz, freno
        un_poco = 1e-4
        self.llega = np.array(caida(golpe), float)
        self.velocidad = (self.llega - np.array(caida(golpe - un_poco), float)) / un_poco * queda

    def __call__(self, t):
        if t < self.golpe:
            return self.caida(t)
        falta = [muelle(t, self.golpe, a, b, self.hz, self.freno) for a, b in zip(np.atleast_1d(self.llega - self.cogida), np.atleast_1d(self.velocidad))]
        v = self.cogida * (1 - self.vuelve(t)) + np.array(falta).reshape(self.llega.shape)
        return float(v) if v.ndim == 0 else v


class Sacar(Guadana):
    """La derecha la trae barriendo desde atrás a la derecha, la levanta y la deja caer; la izquierda sale a su encuentro, la coge y las dos la afirman de un tirón."""

    NOMBRE, JUEGO = "Saque", "Draw"
    BARRE, ARRIBA, CAE, COGE, AFIRMA, FIN = 0.05, 0.235, 0.290, 0.415, 0.545, 1.10
    MOMENTOS = {"barre": BARRE, "coge": COGE, "afirma": AFIRMA}

    # La mano izquierda según viene, suelta, y abierta del todo justo antes de coger (grados de cada falange).
    SUELTA = {"Index1": (-24, 0, 4), "Index2": (-38, 0, 0), "Index3": (-22, 0, 0), "Middle1": (-31, 0, 0), "Middle2": (-44, 0, 0), "Middle3": (-26, 0, 0),
              "Ring1": (-37, 0, -3), "Ring2": (-48, 0, 0), "Ring3": (-28, 0, 0), "Pinky1": (-41, 0, -7), "Pinky2": (-48, 0, 0), "Pinky3": (-28, 0, 0)}
    ABIERTA = {"Index1": (-6, 0, 10), "Index2": (-25, 0, 0), "Index3": (-15, 0, 0), "Middle1": (-9, 0, 2), "Middle2": (-29, 0, 0), "Middle3": (-18, 0, 0),
               "Ring1": (-15, 0, -6), "Ring2": (-32, 0, 0), "Ring3": (-20, 0, 0), "Pinky1": (-20, 0, -14), "Pinky2": (-34, 0, 0), "Pinky3": (-20, 0, 0)}

    def preparar(self):
        super().preparar()
        self.codo0 = {lado: m.mundo("Arm").translation for lado, m in self.e.manos.items()}
        # Los pulgares: agarrando y apartados del mástil.
        self.pulgares = {}
        for lado, m in self.e.manos.items():
            union = m.espejo(m.union["MetaThumb"].to_3x3().to_4x4()).to_3x3()
            agarra = [m.postura[h].to_3x3().to_quaternion() for h in PULGAR]
            fuera = union.inverted() @ Matrix.Rotation(math.radians(48), 3, Vector((-0.5, 1, 1)).normalized()) @ union @ agarra[0].to_matrix()
            self.pulgares[lado] = agarra, [fuera.to_quaternion(), Quaternion((1, 0, 0), math.radians(-8)), Quaternion((1, 0, 0), math.radians(-14))]

        u, cae, c, a, f = self.ARRIBA, self.CAE, self.COGE, self.AFIRMA, self.FIN
        # Tras el golpe queda cogida algo más baja y con la hoja tumbada; las dos manos la afirman de un tirón, con un pequeño rebote.
        vuelve = Suave(Curva((0, 0), (a, 0), (a + 0.150, 1.055), (a + 0.275, 0.990), (a + 0.400, 1), (f, 1)), 0.012)

        def golpeada(cogida, queda, *claves):
            return Golpeada(Suave(Curva(*claves, sigue=True), 0.012), c, cogida, queda, vuelve)

        # La mano derecha, respecto a su sitio en reposo.
        self.derecha = golpeada((0.004, -0.020, -0.012), 0.45,
                                (0, (0.25, -0.64, -0.22)), (0.09, (0.135, -0.170, -0.095)), (u, (0.006, 0.050, -0.014)), (cae, (-0.004, 0.064, -0.006)), (c + 0.02, (0, -0.012, 0.001), (0, -0.75, 0)))
        # Los giros de la guadaña en esa mano (grados): en el plano de la hoja, segando desde la derecha; en el de la pantalla; y
        # alrededor del mástil (+ levanta la punta).
        self.siega = golpeada(-3.0, 0.45, (0, -92), (0.10, -47), (u, 8), (cae, 11.5), (c + 0.02, -4, -240))
        self.alza = golpeada(-4.0, 0.45, (0, 14), (0.10, -5), (u, 16), (cae, 21), (c + 0.02, -5, -330))
        self.rueda = golpeada(-17.0, 0.35, (0, 30), (0.10, 24), (u, 19), (cae, 17), (c + 0.02, -12, -260))
        e = self.codo0["R"]
        x, y, z = e.x, e.z, e.y
        codo_r = Suave(Curva((0, (0.52, -0.96, 0.12)), (0.09, (0.45, -0.53, 0.25)), (u, (0.360, -0.285, 0.325)), (cae, (0.352, -0.268, 0.330)), (c, (0.305, -0.325, 0.343)),
                             (c + 0.07, (0.295, -0.365, 0.335)), (a, (0.293, -0.352, 0.337)), (a + 0.19, (x - 0.003, y + 0.006, z)), (a + 0.38, (x, y, z)), (f, (x, y, z))), 0.016)
        e = self.codo0["L"]
        x, y, z = e.x, e.z, e.y
        codo_l = Suave(Curva((0, (-0.30, -0.86, 0.06)), (0.18, (-0.28, -0.66, 0.08)), (0.30, (-0.200, -0.470, 0.175)), (0.365, (-0.110, -0.420, 0.225)), (c, (-0.022, -0.408, 0.258)),
                             (c + 0.07, (0.004, -0.452, 0.262)), (a, (0.004, -0.444, 0.264)), (a + 0.19, (x, y + 0.006, z)), (a + 0.38, (x, y, z)), (f, (x, y, z))), 0.016)
        self.codos = {"R": codo_r, "L": codo_l}
        # La izquierda viene a donde va a caer el mástil: lo que le falta para llegar y sus giros propios (grados): echada hacia
        # el dorso, vuelta sobre el antebrazo y ladeada hacia el pulgar.
        self.falta = Curva((0, (-0.20, -0.42, -0.14)), (0.17, (-0.19, -0.33, -0.12)), (0.25, (-0.155, -0.165, -0.092)), (0.325, (-0.112, -0.008, -0.066)), (0.368, (-0.066, 0.026, -0.060)), (c, (0, 0, 0), (1.05, -0.78, 1.05)))
        self.atras = Curva((0, -34), (0.19, -30), (0.345, 13), (c - 0.012, 8), (c + 0.030, 0), (f, 0))
        self.vuelta = Curva((0, -40), (0.20, -36), (0.36, -7), (c + 0.015, 0), (f, 0))
        self.ladea = Curva((0, -30), (0.20, -30), (0.33, -15), (c + 0.010, 0), (f, 0))
        # Sus dedos (0 agarrando, 1 sueltos, 2 abiertos) y su pulgar (0 agarrando, 1 apartado).
        self.abre = Curva((0, 1), (0.26, 1), (0.355, 2), (c - 0.020, 1.85), (c + 0.050, 0), (f, 0))
        self.pulgar = Curva((0, 0.40), (0.26, 0.45), (0.355, 0.95), (c, 0.90), (c + 0.080, 0), (f, 0))
        self.afloja = Curva((0, 0), (0.17, 0), (0.285, 0.20), (c - 0.02, 0.10), (c + 0.02, 0), (f, 0))  # La derecha, arriba del todo.
        self.acomoda = Curva((0, 0), (a - 0.03, 0), (a + 0.05, 0.15), (a + 0.17, 0), (f, 0))  # Las dos, al afirmarla: una pasada de los dedos.

    def mueve(self, t):
        punto = self.agarre["R"]
        gira = giro(Vector((0, -1, 0)), self.alza(t)) @ giro(self.normal, -self.siega(t)) @ giro(self.mastil, self.rueda(t))
        return Matrix.Translation(punto + cam(*self.derecha(t))) @ gira @ Matrix.Translation(-punto)

    def palma(self, lado, t):
        if lado == "L":  # Hasta que la coge, va hacia donde estará entonces.
            propio = giro('Z', self.ladea(t)) @ giro('X', self.atras(t)) @ giro('Y', self.vuelta(t))
            return Matrix.Translation(cam(*self.falta(t))) @ self.mueve(max(t, self.COGE)) @ self.e.palma0["L"] @ propio
        # La derecha va siempre pegada al mástil. Al subirla gira a su alrededor para que el antebrazo venga del codo; arriba ya no
        # resbala: lo que ruede el mástil lo da la muñeca.
        return self.rodeando("R", t, self.rodea("R", t, cam(*self.codos["R"](t))) * (1 - paso(0.08, 0.22, t)))

    @property
    def codo_en_reposo(self):
        return self.codo0

    def codo(self, lado, t):
        return cam(*self.codos[lado](t))

    def dedos(self, lado, t):
        out, grados = {}, self.e.manos[lado].grados
        for i, dedo in enumerate(DEDOS):
            for j in (1, 2, 3):  # Cada dedo un poco después que el anterior, y cada falange después que su nudillo.
                hueso, tarde = f"{dedo}{j}", 0.007 * (j - 1)
                pasada = self.acomoda(t - 0.026 * i - tarde)
                k = min(max(self.abre(t - 0.011 * i - tarde), 0), 2) + pasada if lado == "L" else self.afloja(t + 0.012 * (3 - i) - tarde) * (0.6 + 0.2 * i) + pasada
                out[hueso] = [g + (s - g) * min(k, 1) + (o - s) * max(k - 1, 0) for g, s, o in zip(grados[hueso], self.SUELTA[hueso], self.ABIERTA[hueso])]
        agarra, fuera = self.pulgares[lado]
        for j, hueso in enumerate(PULGAR):
            k = (self.pulgar(t - 0.006 * j) if lado == "L" else 0.6 * self.afloja(t - 0.006 * j)) + 0.5 * self.acomoda(t - 0.05 - 0.006 * j)
            out[hueso] = agarra[j].slerp(fuera[j], min(max(k, 0), 1))
        return out


class ConBrazos(Guadana):
    """La guadaña con los antebrazos subiendo de muy abajo, de un tronco que se gira con ella: así las manos dan la vuelta al mástil y nunca se ve la manga."""

    CUERPO = ((0, 0), (1, 0))                # Cuánto se gira el tronco (grados, + a la derecha).
    CORRE = ((0, 0), (1, 0))                 # Lo que se corre la derecha por el mástil, hacia la hoja (metros).
    ABRE = ((0, 0), (1, 0))                  # Cuánto se va el codo izquierdo hacia atrás y hacia fuera.
    SUELTO = ((0, 0), (0.12, 1), (1, 1))     # Los codos: 0, donde los deja la mano en reposo; 1, donde les pide el cuerpo.
    POSTURAS = ()                            # (segundo, dónde la mano izquierda, hacia dónde el mástil, hacia dónde la hoja); sin nada, en reposo.
    SACUDE = ()

    def preparar(self):
        super().preparar()
        self.codo0 = Guadana.codo_en_reposo.fget(self)
        claves = [(t, self.quieta if not p else postura(*p)) for t, *p in self.POSTURAS]
        self.mueve = Recorrido(self.quieta, self.agarre["R"], *claves, golpes=[Golpe(*g) for g in self.SACUDE], sigma=0.014)
        self.gira, self.corre, self.abre, self.suelto = (Suave(Curva(*c), sigma) for c, sigma in ((self.CUERPO, 0.02), (self.CORRE, 0.012), (self.ABRE, 0.015), (self.SUELTO, 0.015)))
        self.vueltas = {lado: self.alrededor(lado) for lado in "RL"}

    def alrededor(self, lado):
        """
        Cuánto gira esa mano alrededor del mástil en cada momento para que el antebrazo le venga del codo. Donde el antebrazo va a lo largo
        del mástil cualquier giro vale: ahí mandan los momentos de antes y de después, y así nunca da la vuelta de golpe.
        """
        paso_t, sigma = 1 / 240, 0.03
        antes = int(4 * sigma / paso_t)
        momentos = np.arange(-antes, int((self.FIN + 0.1) / paso_t) + antes) * paso_t
        grados, peso = np.zeros(len(momentos)), np.ones(len(momentos))
        for i, t in enumerate(momentos):
            if t <= 0:
                continue
            m, eje, punto = self.sitio(lado, t)
            muneca = m @ self.e.palma0[lado].translation
            for _ in range(3):  # El codo depende de la muñeca y la muñeca, de lo que gire la mano.
                codo = self.brazo(lado, t, muneca)
                g = self.rodea(lado, t, codo)
                muneca = self.rodeando(lado, t, g).translation
            grados[i] = grados[i - 1] + (g - grados[i - 1] + 180) % 360 - 180
            peso[i] = max((punto - codo).normalized().cross(eje).length_squared, 0.02) ** 2
        campana = np.exp(-0.5 * (np.arange(-antes, antes + 1) * paso_t / sigma) ** 2)
        suave = np.convolve(grados * peso, campana, "same") / np.convolve(peso, campana, "same")
        return lambda t: float(np.interp(t, momentos, suave)) * self.suelto(t)

    @property
    def codo_en_reposo(self):
        return self.codo0

    def resbala(self, lado, t):
        return self.corre(t) if lado == "R" else 0.0

    def brazo(self, lado, t, muneca):
        """De dónde sale el antebrazo para esa muñeca."""
        def codo(muneca, grados, abre=0.0):
            g = math.radians(grados)
            x, y, z = COSTADO[lado]
            costado = cam(x * math.cos(g) - z * math.sin(g), y, z * math.cos(g) - x * math.sin(g)).lerp(cam(*CODO_FUERA), abre)
            return muneca + (costado - muneca).normalized() * self.e.manos[lado].antebrazo

        en_reposo = self.codo0[lado] - codo(self.e.palma0[lado].translation, 0)
        return codo(muneca, self.gira(t), self.abre(t) if lado == "L" else 0.0) + en_reposo * (1 - self.suelto(t))

    def agarrada(self, lado, t):
        """La palma en el mástil."""
        return self.rodeando(lado, t, self.vueltas[lado](t))

    def palma(self, lado, t):
        return self.agarrada(lado, t)

    def codo(self, lado, t):
        palma = self.palma(lado, t)
        return self.e.con_muneca(lado, palma, self.brazo(lado, t, palma.translation))

    def dedos(self, lado, t):
        return self.dedos_de[lado](t)


class Lanzar(ConBrazos):
    """
    Coge impulso como para segar y a mitad del golpe la suelta: las dos manos se abren y se van detrás de ella hasta salir de la pantalla.
    Desde SUELTA la guadaña de aquí ya no se ve en el juego: vuela una copia (ScytheBoomerang).
    """

    NOMBRE, JUEGO = "Lanzamiento", "Throw"
    SUELTA, FUERA, FIN = 11 / 60, 0.50, 0.55
    OCULTA = (SUELTA, 9)  # Cuándo no se ve la guadaña.
    MOMENTOS = {"siega": 7 / 60, "suelta": SUELTA, "fuera": FUERA}
    CUERPO = ((0, 0), (0.10, 24), (0.19, -8), (0.30, -34), (FIN, -30))
    CORRE = ((0, 0), (0.12, 0.01), (0.20, -0.10), (FIN, -0.10))
    SUELTO = ((0, 0), (0.09, 1), (FIN, 1))
    POSTURAS = ((0,),
                (0.055, (-0.132, -0.176, 0.408), (0.93, 0.26, 0.10), (-0.14, 0.36, 0.92)),
                (0.105, (-0.145, -0.196, 0.405), (0.90, 0.31, -0.28), (0.30, 0.16, 0.94)),
                (0.145, (-0.130, -0.205, 0.385), (0.95, 0.26, 0.16), (-0.20, 0.24, 0.95)),
                (0.190, (-0.085, -0.205, 0.375), (0.55, 0.28, 0.79), (-0.80, 0.16, 0.56)),
                (0.230, (-0.080, -0.225, 0.370), (0.10, 0.28, 0.95), (-0.98, 0.10, 0.08)),
                (FIN, (-0.080, -0.230, 0.370), (0.05, 0.28, 0.96), (-0.98, 0.10, 0.04)))

    def preparar(self):
        super().preparar()
        s, der, izq = self.SUELTA, self.e.manos["R"], self.e.manos["L"]
        self.va = {
            "R": Camino().pega(0, s, lambda t: self.agarrada("R", t), sale=(-0.3, 0.2, 0.6))
                         .por(0.250, der.en((-0.045, -0.095, 0.600), (-0.74, 0.42, 0.52), (0.30, 0.85, -0.42)))
                         .por(0.330, der.en((-0.095, -0.115, 0.565), (-0.84, 0.38, 0.38), (0.34, 0.90, -0.26)))
                         .por(self.FUERA, der.en((-0.060, -0.500, 0.380), (-0.55, 0.62, 0.55), (0.10, 0.70, -0.70)))
                         .por(self.FIN, der.en((-0.040, -0.560, 0.360), (-0.50, 0.65, 0.56), (0.10, 0.68, -0.72))),
            "L": Camino().pega(0, s, lambda t: self.agarrada("L", t), sale=(-0.6, 0.1, 0.3))
                         .por(0.250, izq.en((-0.190, -0.185, 0.430), (-0.20, 0.88, 0.42), (-0.30, -0.44, 0.84)))
                         .por(0.330, izq.en((-0.262, -0.218, 0.415), (-0.16, 0.90, 0.42), (-0.10, -0.42, 0.90)))
                         .por(self.FUERA, izq.en((-0.270, -0.520, 0.320), (0.05, 0.86, 0.50), (0.10, -0.50, 0.86)))
                         .por(self.FIN, izq.en((-0.270, -0.570, 0.310), (0.05, 0.86, 0.50), (0.10, -0.50, 0.86)))}
        self.dedos_de = {lado: self.posturas(lado, (0, ""), (0.075, self.floja(lado, 0.2), -1), (0.135, "", 0), (s - 0.032, "", 0), (s + 0.026, "abierta", -1), (0.33, "abierta"), (0.47, "suelta", 1), (self.FIN + 0.1, "suelta"),
                                             turno=0.007, falange=0.004) for lado in "RL"}

    def palma(self, lado, t):
        return self.va[lado](t)


class Coger(ConBrazos):
    """
    Las manos suben abiertas a por la guadaña que vuelve y la esperan (ESPERA: ahí se para la toma hasta que llega); la cogen, el golpe las
    echa hacia atrás y la devuelven a su sitio. Hasta ESPERA la guadaña no se ve: está volando.
    """

    NOMBRE, JUEGO = "Vuelta", "Catch"
    ESPERA, COGE, FIN = 14 / 60, 17 / 60, 1.15
    OCULTA = (-9, ESPERA)
    MOMENTOS = {"espera": ESPERA, "coge": COGE}
    CUERPO = ((0, -10), (COGE, -8), (0.40, 14), (0.70, 0), (FIN, 0))
    SUELTO = ((0, 1), (0.45, 1), (0.80, 0), (FIN, 0))
    RECIBE = (-0.100, -0.130, 0.480), (0.82, 0.34, 0.46), (-0.50, 0.48, 0.72)
    POSTURAS = ((0, *RECIBE), (COGE, *RECIBE),
                (0.365, (-0.095, -0.205, 0.375), (0.90, 0.13, 0.40), (-0.40, 0.42, 0.81)),
                (0.480, (-0.108, -0.200, 0.385), (0.90, 0.15, 0.41), (-0.42, 0.46, 0.78)),
                (0.660, (-0.119, -0.163, 0.417), (0.888, 0.190, 0.418), (-0.448, 0.53, 0.72)),
                (0.780,), (FIN,))
    SACUDE = ((COGE, (0.10, -0.22, -0.40), (20, 42, -75), 3.4, 0.40),)

    def preparar(self):
        super().preparar()
        c, w, der, izq = self.COGE, self.ESPERA, self.e.manos["R"], self.e.manos["L"]

        def abierta(lado, cuanto):  # La palma, a esa distancia del mástil.
            m = self.agarrada(lado, c)
            palma = m.to_3x3() @ self.e.manos[lado].local["Hand"].to_3x3().inverted() @ Vector((0, 0, -1))
            return Matrix.Translation(-palma * cuanto) @ m

        self.va = {
            "R": Camino().por(0, der.en((0.24, -0.56, 0.36), (-0.10, 0.88, 0.46), (0.05, 0.46, -0.88)))
                         .por(0.120, der.en((0.215, -0.270, 0.500), (-0.22, 0.80, 0.55), (0.10, 0.60, -0.78)))
                         .por(w - 0.035, abierta("R", 0.050)).por(w, abierta("R", 0.046))
                         .pega(c, self.FIN, lambda t: self.agarrada("R", t)),
            "L": Camino().por(0.02, izq.en((-0.26, -0.56, 0.32), (0.05, 0.86, 0.50), (0.10, -0.50, 0.86)))
                         .por(0.135, izq.en((-0.195, -0.300, 0.420), (-0.20, 0.84, 0.50), (-0.12, -0.54, 0.83)))
                         .por(w - 0.025, abierta("L", 0.050)).por(w, abierta("L", 0.046))
                         .pega(c, self.FIN, lambda t: self.agarrada("L", t))}
        self.dedos_de = {lado: self.posturas(lado, (0, "suelta"), (0.09, "suelta"), (0.185, "abierta", -1), (w, "abierta", 0), (c + 0.006, "", 1), (0.62, ""), (0.74 + tarde, self.floja(lado, 0.32), -1),
                                             (0.90 + tarde, "", 1), (self.FIN + 0.1, ""), turno=0.012, falange=0.005) for lado, tarde in (("R", 0.0), ("L", 0.05))}

    def palma(self, lado, t):
        return self.va[lado](t)


TOMAS = (Sacar, Lanzar, Coger)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "ScytheTomas.blend"), ARMA, REPOSO, TOMAS, de=MANOS, giros=GIROS)
