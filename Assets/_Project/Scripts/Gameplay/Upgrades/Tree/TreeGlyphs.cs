using System;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>Icono de una mejora en el árbol. Se dibujan por código (<see cref="TreeGlyphs"/>).</summary>
    public enum UpgradeGlyph
    {
        None = 0,
        Skull = 1,
        Scythe = 2,
        Hourglass = 3,
        /// <summary>Antes la mira del crítico (quitado): el atlas está lleno, así que el cuervo ocupa su celda.</summary>
        Crow = 4,
        Infinity = 5,
        /// <summary>Antes el tajo devastador (quitado): su celda la ocupa la oleada de cuervos.</summary>
        CrowWave = 6,
        Echo = 7,
        Cloud = 8,
        CloudRing = 9,
        Recharge = 10,
        /// <summary>Antes las fauces de la sombra (fuera del árbol): su celda la ocupa el Chaparrón de la pistola.</summary>
        Downpour = 11,
        Moon = 12,
        /// <summary>Antes la marca del contagio (fuera del árbol): su celda la ocupa el hálito helado.</summary>
        Frost = 13,
        Breath = 14,
        /// <summary>Antes el mal fulminante (fuera del árbol): su celda la ocupa la hora final.</summary>
        Doom = 15,
        /// <summary>Antes la cadena del contagio (fuera del árbol): su celda la ocupan las siete sombras del cuchillo.</summary>
        SevenShadows = 16,
        /// <summary>El báculo de plaga. Antes el signo de peligro biológico, que no se parecía al arma.</summary>
        /// <summary>El báculo de plaga. Antes el signo de peligro biológico, que no se parecía al arma.</summary>
        Plague = 17,
        Soul = 18,
        Chalice = 19,
        Crown = 20,
        Aura = 21,
        Footsteps = 22,
        Chevrons = 23,
        Crowd = 24,
        Bell = 25,
        Lock = 26,
        Close = 27,
        Pistol = 28,
        Smg = 29,
        Grenade = 30,
        Bullet = 31,
        Magazine = 32,
        Explosion = 33,
        CursedBullet = 34,
        Hand = 35,
        Chainsaw = 36,
        Knife = 37,
        Minigun = 38,
        Launcher = 39,
    }

    /// <summary>
    /// Iconos del árbol de mejoras dibujados con formas (sin texturas): tinta sobre hueso.
    /// Coordenadas de -1 a 1, y hacia arriba; cada icono ocupa más o menos de -0,85 a 0,85.
    /// C# puro, sin Unity.
    /// </summary>
    public static class TreeGlyphs
    {
        /// <summary>Iconos más uno (el 0 es «ninguno»). El atlas tiene 64 celdas y los iconos empiezan en la 24: con 40 está lleno.</summary>
        public const int Count = 40;

        private const float Pi = (float)Math.PI;

        public static void Draw(UpgradeGlyph glyph, GlyphCanvas c)
        {
            switch (glyph)
            {
                case UpgradeGlyph.Skull: Skull(c); break;
                case UpgradeGlyph.Scythe: Scythe(c); break;
                case UpgradeGlyph.Hourglass: Hourglass(c); break;
                case UpgradeGlyph.Crow: Crow(c); break;
                case UpgradeGlyph.Infinity: Infinity(c); break;
                case UpgradeGlyph.CrowWave: CrowWave(c); break;
                case UpgradeGlyph.Echo: Echo(c); break;
                case UpgradeGlyph.Cloud: Cloud(c); break;
                case UpgradeGlyph.CloudRing: CloudRing(c); break;
                case UpgradeGlyph.Recharge: Recharge(c); break;
                case UpgradeGlyph.Downpour: Downpour(c); break;
                case UpgradeGlyph.Moon: Moon(c); break;
                case UpgradeGlyph.Frost: Frost(c); break;
                case UpgradeGlyph.Breath: Breath(c); break;
                case UpgradeGlyph.Doom: Doom(c); break;
                case UpgradeGlyph.SevenShadows: SevenShadows(c); break;
                case UpgradeGlyph.Plague: Plague(c); break;
                case UpgradeGlyph.Soul: Soul(c, true); break;
                case UpgradeGlyph.Chalice: Chalice(c); break;
                case UpgradeGlyph.Crown: Crown(c); break;
                case UpgradeGlyph.Aura: Aura(c); break;
                case UpgradeGlyph.Footsteps: Footsteps(c); break;
                case UpgradeGlyph.Chevrons: Chevrons(c); break;
                case UpgradeGlyph.Crowd: Crowd(c); break;
                case UpgradeGlyph.Bell: Bell(c); break;
                case UpgradeGlyph.Lock: Lock(c); break;
                case UpgradeGlyph.Close: Close(c); break;
                case UpgradeGlyph.Pistol: Pistol(c); break;
                case UpgradeGlyph.Smg: Smg(c); break;
                case UpgradeGlyph.Grenade: Grenade(c); break;
                case UpgradeGlyph.Bullet: Bullet(c); break;
                case UpgradeGlyph.Magazine: Magazine(c); break;
                case UpgradeGlyph.Explosion: Explosion(c); break;
                case UpgradeGlyph.CursedBullet: CursedBullet(c); break;
                case UpgradeGlyph.Hand: Hand(c); break;
                case UpgradeGlyph.Chainsaw: Chainsaw(c); break;
                case UpgradeGlyph.Knife: Knife(c); break;
                case UpgradeGlyph.Minigun: Minigun(c); break;
                case UpgradeGlyph.Launcher: Launcher(c); break;
            }
        }

        private static void Pistol(GlyphCanvas c)
        {
            c.Paint(G.Box(0f, 0.34f, 0.82f, 0.2f, 0.05f));
            c.Paint(G.Box(0.1f, 0.1f, 0.62f, 0.1f, 0.03f));
            c.Paint(G.Poly(0.34f, 0.14f, 0.76f, 0.14f, 0.9f, -0.76f, 0.46f, -0.76f));
            c.Paint(G.Ring(0.12f, -0.1f, 0.2f, 0.09f));
            for (int i = 0; i < 4; i++)
            {
                float x = 0.42f + 0.11f * i;
                c.Erase(G.Line(x, 0.22f, x + 0.05f, 0.46f, 0.045f));
            }
        }

        private static void Smg(GlyphCanvas c)
        {
            // Como el modelo, boca a la izquierda: cañón corto, guardamanos, miras, cargador largo, empuñadura y culata hueca.
            c.Paint(G.Box(-0.84f, 0.3f, 0.12f, 0.04f, 0.01f));           // Cañón.
            c.Paint(G.Box(-0.59f, 0.3f, 0.22f, 0.1f, 0.02f));            // Guardamanos.
            c.Paint(G.Box(-0.08f, 0.26f, 0.35f, 0.15f, 0.03f));          // Cajón.
            c.Paint(G.Box(-0.76f, 0.45f, 0.03f, 0.08f, 0.01f));          // Miras.
            c.Paint(G.Box(0.2f, 0.45f, 0.03f, 0.08f, 0.01f));
            c.Paint(G.Poly(-0.37f, 0.14f, -0.15f, 0.14f, -0.24f, -0.62f, -0.46f, -0.62f)); // Cargador.
            c.Erase(G.Line(-0.48f, 0.0f, -0.08f, 0.0f, 0.045f));         // Donde encaja en el cajón.
            c.Paint(G.Poly(0.03f, 0.14f, 0.23f, 0.14f, 0.35f, -0.28f, 0.15f, -0.34f)); // Empuñadura.
            c.Paint(G.Poly(0.25f, 0.4f, 0.93f, 0.33f, 0.93f, -0.22f, 0.79f, -0.22f, 0.79f, 0.05f, 0.55f, 0.1f, 0.25f, 0.1f)); // Culata.
            c.Erase(G.Poly(0.34f, 0.31f, 0.78f, 0.255f, 0.78f, 0.17f, 0.56f, 0.22f, 0.34f, 0.22f));
        }

        private static void Chainsaw(GlyphCanvas c)
        {
            c.Paint(G.Box(-0.46f, -0.06f, 0.5f, 0.15f, 0.08f)); // Espada y dientes.
            for (int i = 0; i < 5; i++)
            {
                float x = -0.88f + 0.19f * i;
                c.Paint(G.Poly(x, 0.07f, x + 0.13f, 0.07f, x + 0.02f, 0.24f));
                c.Paint(G.Poly(x, -0.19f, x + 0.13f, -0.19f, x + 0.11f, -0.36f));
            }

            c.Paint(G.Box(0.34f, -0.06f, 0.32f, 0.3f, 0.07f)); // Motor.
            c.Erase(G.Ring(0.34f, -0.06f, 0.15f, 0.05f));
            c.Paint(G.Ring(0.22f, 0.3f, 0.24f, 0.09f)); // Asas.
            c.Paint(G.Ring(0.74f, -0.04f, 0.2f, 0.1f));
        }

        private static void Minigun(GlyphCanvas c)
        {
            // De lado, boca a la izquierda: tres cañones con dos abrazaderas, cajón con asa, motor, empuñadura y caja de balas.
            for (int i = 0; i < 3; i++)
            {
                float y = 0.2f + 0.13f * (i - 1);
                c.Paint(G.Line(-0.92f, y, -0.1f, y, 0.07f));
            }

            c.Paint(G.Box(-0.82f, 0.2f, 0.06f, 0.25f, 0.02f));
            c.Paint(G.Box(-0.42f, 0.2f, 0.05f, 0.23f, 0.02f));
            c.Paint(G.Box(0.28f, 0.2f, 0.42f, 0.22f, 0.05f));  // Cajón.
            c.Paint(G.Ring(0.24f, 0.5f, 0.17f, 0.06f));        // Asa.
            c.Erase(G.Box(0.24f, 0.36f, 0.24f, 0.08f, 0f));
            c.Paint(G.Box(0.82f, 0.2f, 0.12f, 0.16f, 0.06f));  // Motor.
            c.Paint(G.Poly(0.42f, 0.0f, 0.62f, 0.0f, 0.7f, -0.5f, 0.5f, -0.5f)); // Empuñadura.
            c.Paint(G.Box(0.12f, -0.26f, 0.2f, 0.24f, 0.04f)); // Caja de balas.
        }

        private static void Launcher(GlyphCanvas c)
        {
            // Como el modelo, boca a la izquierda: cañón gordo, puño delantero, tambor a la vista en su marco, cajón y empuñadura.
            c.Paint(G.Box(-0.5f, 0.23f, 0.4f, 0.13f, 0.02f));             // Cañón.
            c.Paint(G.Box(-0.87f, 0.23f, 0.06f, 0.18f, 0.02f));          // Boca.
            c.Paint(G.Poly(-0.91f, 0.38f, -0.81f, 0.38f, -0.84f, 0.55f, -0.89f, 0.55f)); // Mira.
            c.Paint(G.Poly(-0.58f, 0.16f, -0.42f, 0.16f, -0.38f, -0.26f, -0.53f, -0.26f)); // Puño delantero.
            c.Paint(G.Box(0.12f, 0.35f, 0.26f, 0.035f, 0.01f));          // Marco del tambor.
            c.Paint(G.Box(-0.1f, 0.13f, 0.045f, 0.255f, 0.02f));
            c.Paint(G.Box(0.14f, 0.09f, 0.155f, 0.2f, 0.04f));           // Tambor, con dos estrías.
            c.Erase(G.Line(0.05f, 0.155f, 0.23f, 0.155f, 0.045f));
            c.Erase(G.Line(0.05f, 0.025f, 0.23f, 0.025f, 0.045f));
            c.Paint(G.Poly(0.34f, 0.32f, 0.4f, 0.38f, 0.84f, 0.38f, 0.92f, 0.3f, 0.92f, -0.08f, 0.34f, -0.08f)); // Cajón.
            c.Paint(G.Poly(0.56f, -0.06f, 0.75f, -0.06f, 0.8f, -0.52f, 0.61f, -0.52f)); // Empuñadura.
            c.Paint(G.Arc(0.46f, -0.08f, 0.13f, 180f, 360f, 0.055f));      // Guardamonte.
        }

        private static void Knife(GlyphCanvas c)
        {
            // Cuchillo de caza en diagonal, punta abajo a la izquierda: hoja ancha con barriga y contrafilo curvo.
            c.Push(-0.1f, 0.1f, 1.05f, 45f);
            c.Paint(G.Poly(-0.13f, -0.2f, 0.13f, -0.2f, 0.15f, -0.5f, 0.12f, -0.72f, 0.04f, -0.9f, -0.02f, -0.76f, -0.13f, -0.62f));
            c.Erase(G.Line(-0.05f, -0.26f, -0.05f, -0.52f, 0.035f)); // Vaceo.
            c.Paint(G.Box(0f, -0.15f, 0.25f, 0.05f, 0.03f));        // Guarda.
            c.Paint(G.Box(0f, 0.2f, 0.11f, 0.3f, 0.06f));          // Mango.
            for (int i = 0; i < 3; i++)
            {
                c.Erase(G.Circle(0.12f, 0.04f + 0.14f * i, 0.04f)); // Dedos.
            }

            c.Paint(G.Box(0f, 0.54f, 0.13f, 0.06f, 0.04f));        // Pomo.
            c.Pop();
        }

        private static void Grenade(GlyphCanvas c)
        {
            c.Push(-0.06f, -0.22f, 0.82f);
            Skull(c);
            c.Pop();
            c.Paint(G.Box(-0.06f, 0.5f, 0.16f, 0.12f, 0.03f));
            c.Paint(G.Curve(-0.06f, 0.64f, 0.3f, 0.72f, 0.56f, 0.5f, 0.62f, 0.1f, 0.12f, 0.08f));
            c.Paint(G.Ring(-0.42f, 0.66f, 0.17f, 0.07f));
        }

        private static void BulletShape(GlyphCanvas c)
        {
            c.Paint(G.Box(0f, -0.3f, 0.26f, 0.42f, 0.03f));
            c.Paint(G.Circle(0f, 0.2f, 0.26f));
            c.Paint(G.Poly(-0.25f, 0.24f, 0.25f, 0.24f, 0.08f, 0.72f, -0.08f, 0.72f));
            c.Erase(G.Line(-0.3f, 0.1f, 0.3f, 0.1f, 0.06f));
            c.Erase(G.Line(-0.3f, -0.56f, 0.3f, -0.56f, 0.06f));
        }

        private static void Bullet(GlyphCanvas c)
        {
            // Una bala en vuelo y lo que deja atrás.
            c.Push(0.22f, 0.22f, 0.86f, -45f);
            BulletShape(c);
            c.Pop();
            c.Paint(G.Line(-0.86f, -0.5f, -0.5f, -0.14f, 0.07f));
            c.Paint(G.Line(-0.78f, -0.78f, -0.36f, -0.36f, 0.07f));
            c.Paint(G.Line(-0.5f, -0.86f, -0.14f, -0.5f, 0.07f));
        }

        private static void Magazine(GlyphCanvas c)
        {
            c.Paint(G.Poly(-0.34f, 0.44f, 0.3f, 0.44f, 0.14f, -0.72f, -0.5f, -0.72f));
            c.Paint(G.Box(-0.19f, -0.76f, 0.42f, 0.09f, 0.03f));
            for (int i = 0; i < 3; i++)
            {
                float y = 0.2f - 0.26f * i;
                c.Erase(G.Line(-0.24f - 0.04f * i, y, 0.12f - 0.04f * i, y, 0.09f));
            }

            c.Paint(G.Line(-0.24f, 0.6f, 0.26f, 0.6f, 0.16f));
            c.Paint(G.Line(0.62f, -0.5f, 0.62f, 0.5f, 0.1f));
            c.Paint(G.Poly(0.62f, 0.82f, 0.4f, 0.42f, 0.84f, 0.42f));
        }

        private static void Explosion(GlyphCanvas c)
        {
            c.Paint(G.Star(0f, 0f, 9, 0.94f, 0.5f));
            c.Erase(G.Star(0f, 0f, 9, 0.56f, 0.3f));
            c.Paint(G.Circle(0f, 0f, 0.16f));
        }

        private static void CursedBullet(GlyphCanvas c)
        {
            c.Paint(G.Star(0f, 0f, 12, 0.97f, 0.74f));
            c.Push(0f, -0.02f, 0.78f);
            c.Erase(G.Box(0f, -0.3f, 0.36f, 0.5f, 0.05f));
            c.Erase(G.Circle(0f, 0.2f, 0.36f));
            c.Erase(G.Poly(-0.34f, 0.28f, 0.34f, 0.28f, 0.1f, 0.88f, -0.1f, 0.88f));
            BulletShape(c);
            c.Pop();
        }

        private static void Hand(GlyphCanvas c)
        {
            // La mano de la Muerte, abierta y de frente: palma, cuatro dedos de falanges marcadas y el pulgar.
            c.Paint(G.Box(0.02f, -0.36f, 0.36f, 0.3f, 0.16f));
            c.Paint(G.Taper(0.02f, -0.62f, 0.02f, -0.95f, 0.34f, 0.26f));
            float[] fingerX = { -0.27f, -0.08f, 0.12f, 0.31f };
            float[] fingerTop = { 0.42f, 0.66f, 0.62f, 0.38f };
            for (int i = 0; i < 4; i++)
            {
                float lean = (i - 1.5f) * 0.05f;
                float x0 = fingerX[i], y0 = -0.12f;
                float x1 = fingerX[i] + lean, y1 = fingerTop[i];
                c.Paint(G.Taper(x0, y0, x1, y1, 0.15f, 0.11f));

                // Nudillos: dos cortes finos que separan las falanges.
                for (int k = 1; k <= 2; k++)
                {
                    float t = k / 3f + 0.04f;
                    float kx = x0 + (x1 - x0) * t, ky = y0 + (y1 - y0) * t;
                    c.Erase(G.Line(kx - 0.09f, ky, kx + 0.09f, ky, 0.032f));
                }
            }

            c.Paint(G.Curve(-0.3f, -0.42f, -0.56f, -0.36f, -0.7f, -0.12f, -0.72f, 0.1f, 0.17f, 0.11f));
            c.Erase(G.Line(-0.72f, -0.18f, -0.54f, -0.24f, 0.032f));

            // Huecos entre los huesos de la palma.
            c.Erase(G.Line(-0.1f, -0.5f, -0.06f, -0.2f, 0.035f));
            c.Erase(G.Line(0.12f, -0.5f, 0.14f, -0.2f, 0.035f));
        }

        private static void Skull(GlyphCanvas c)
        {
            c.Paint(G.Circle(0f, 0.17f, 0.62f));
            c.Paint(G.Box(0f, -0.2f, 0.44f, 0.3f, 0.18f));
            c.Paint(G.Box(0f, -0.5f, 0.29f, 0.22f, 0.12f));
            // Sienes hundidas bajo los pómulos.
            c.Erase(G.Circle(-0.6f, -0.4f, 0.17f));
            c.Erase(G.Circle(0.6f, -0.4f, 0.17f));
            // Cuencas, un poco caídas hacia fuera: mirada dura.
            c.Erase(G.Ellipse(-0.25f, 0.02f, 0.2f, 0.16f, -16f));
            c.Erase(G.Ellipse(0.25f, 0.02f, 0.2f, 0.16f, 16f));
            c.Erase(G.Poly(0f, -0.1f, -0.085f, -0.3f, 0.085f, -0.3f));
            for (int i = 0; i < 4; i++)
            {
                float x = -0.165f + 0.11f * i;
                c.Erase(G.Line(x, -0.47f, x, -0.66f, 0.042f));
            }

            c.Erase(G.Line(-0.24f, -0.56f, 0.24f, -0.56f, 0.03f));
        }

        private static void Scythe(GlyphCanvas c)
        {
            // Mástil en diagonal, de abajo a la derecha arriba a la izquierda, con su manija.
            c.Paint(G.Curve(0.6f, -0.93f, 0.3f, -0.5f, -0.2f, 0.18f, -0.5f, 0.68f, 0.14f, 0.12f));
            c.Paint(G.Line(0.1f, -0.2f, -0.16f, -0.38f, 0.12f));
            // Hoja larga: sale de lo alto del mástil hacia la derecha, en arco, y cae afilándose.
            c.Paint(G.Curve(-0.5f, 0.68f, -0.08f, 1.08f, 0.66f, 0.98f, 0.96f, 0.26f, 0.4f, 0.02f));
            c.Paint(G.Circle(-0.5f, 0.68f, 0.13f));
        }

        private static void Hourglass(GlyphCanvas c)
        {
            c.Paint(G.Box(0f, 0.76f, 0.52f, 0.08f, 0.04f));
            c.Paint(G.Box(0f, -0.76f, 0.52f, 0.08f, 0.04f));
            c.Paint(G.Curve(-0.38f, 0.68f, -0.42f, 0.25f, -0.06f, 0.16f, -0.06f, 0f, 0.085f, 0.085f));
            c.Paint(G.Curve(0.38f, 0.68f, 0.42f, 0.25f, 0.06f, 0.16f, 0.06f, 0f, 0.085f, 0.085f));
            c.Paint(G.Curve(-0.38f, -0.68f, -0.42f, -0.25f, -0.06f, -0.16f, -0.06f, 0f, 0.085f, 0.085f));
            c.Paint(G.Curve(0.38f, -0.68f, 0.42f, -0.25f, 0.06f, -0.16f, 0.06f, 0f, 0.085f, 0.085f));
            // Arena: queda poca arriba, cae un hilo y se amontona abajo.
            c.Paint(G.Poly(-0.2f, 0.36f, 0.2f, 0.36f, 0f, 0.12f));
            c.Paint(G.Line(0f, 0.1f, 0f, -0.4f, 0.04f));
            c.Paint(G.Poly(-0.34f, -0.66f, 0.34f, -0.66f, 0.12f, -0.4f, 0f, -0.34f, -0.12f, -0.4f));
        }

        private static void Crow(GlyphCanvas c)
        {
            // Posado, de perfil y mirando a la izquierda: pico grande, cuerpo inclinado, ala plegada, cola y patas.
            c.Paint(G.Poly(-0.44f, 0.72f, -0.64f, 0.62f, -0.95f, 0.36f, -0.6f, 0.4f, -0.4f, 0.36f)); // Pico.
            c.Paint(G.Circle(-0.32f, 0.54f, 0.25f));                                                  // Cabeza.
            c.Paint(G.Taper(-0.26f, 0.42f, -0.02f, 0.04f, 0.44f, 0.72f));                             // Cuello y pecho.
            c.Paint(G.Ellipse(0.08f, -0.04f, 0.5f, 0.33f, -38f));                                     // Cuerpo.
            c.Paint(G.Poly(0.2f, 0.06f, 0.52f, -0.16f, 0.95f, -0.66f, 0.72f, -0.76f, 0.24f, -0.4f)); // Cola.
            c.Paint(G.Line(-0.02f, -0.3f, -0.08f, -0.84f, 0.08f));                                    // Patas.
            c.Paint(G.Line(0.2f, -0.36f, 0.16f, -0.84f, 0.08f));
            c.Paint(G.Line(-0.28f, -0.84f, 0.36f, -0.84f, 0.09f));
            c.Erase(G.Circle(-0.38f, 0.58f, 0.065f));                                                 // Ojo.
            c.Erase(G.Curve(-0.1f, 0.24f, -0.12f, -0.12f, 0.16f, -0.26f, 0.6f, -0.52f, 0.075f, 0.03f)); // Ala.
            c.Erase(G.Curve(0.12f, 0.0f, 0.24f, -0.14f, 0.38f, -0.24f, 0.56f, -0.36f, 0.05f, 0.02f));
        }

        private static void Infinity(GlyphCanvas c)
        {
            const int segments = 72;
            var xy = new float[(segments + 1) * 2];
            for (int i = 0; i <= segments; i++)
            {
                float t = 2f * Pi * i / segments;
                float sin = (float)Math.Sin(t), cos = (float)Math.Cos(t);
                float denominator = 1f + sin * sin;
                xy[2 * i] = 0.84f * cos / denominator;
                xy[2 * i + 1] = 1.25f * 0.84f * sin * cos / denominator;
            }

            c.Paint(G.Path(0.15f, xy));
        }

        private static void CrowWave(GlyphCanvas c)
        {
            // Un cuervo lanzado hacia la derecha, visto desde arriba: pico, alas echadas atrás, cola en abanico y su estela.
            c.Paint(G.Ellipse(0.16f, 0f, 0.5f, 0.15f, 0f));
            c.Paint(G.Circle(0.6f, 0f, 0.16f));
            c.Paint(G.Poly(0.68f, 0.11f, 0.98f, 0f, 0.68f, -0.11f));
            c.Paint(G.Poly(-0.2f, 0.07f, -0.66f, 0.2f, -0.6f, 0f, -0.66f, -0.2f, -0.2f, -0.07f));
            for (int side = -1; side <= 1; side += 2)
            {
                c.Paint(G.Poly(0.46f, side * 0.08f, 0.34f, side * 0.52f, -0.34f, side * 0.94f, -0.2f, side * 0.6f, -0.14f, side * 0.08f));
                c.Paint(G.Line(-0.94f, side * 0.48f, -0.46f, side * 0.48f, 0.08f));
            }

            c.Paint(G.Line(-0.96f, 0f, -0.76f, 0f, 0.08f));
        }

        private static void Echo(GlyphCanvas c)
        {
            // Una hoja en media luna y el eco de su golpe.
            c.Paint(G.Circle(-0.46f, 0f, 0.38f));
            c.Erase(G.Circle(-0.3f, 0.12f, 0.33f));
            c.Paint(G.Arc(-0.46f, 0f, 0.62f, -44f, 44f, 0.1f));
            c.Paint(G.Arc(-0.46f, 0f, 0.9f, -38f, 38f, 0.09f));
            c.Paint(G.Arc(-0.46f, 0f, 1.17f, -32f, 32f, 0.08f));
        }

        /// <summary>Espectro: la sombra que deja la Muerte (un fantasma con la cola en jirones).</summary>
        private static void Cloud(GlyphCanvas c)
        {
            c.Push(0f, 0f, 1f, -8f);
            c.Paint(G.Circle(0f, 0.2f, 0.62f));
            c.Paint(G.Box(0f, -0.25f, 0.62f, 0.45f));
            c.Paint(G.Circle(-0.41f, -0.7f, 0.21f));
            c.Paint(G.Circle(0f, -0.7f, 0.21f));
            c.Paint(G.Circle(0.41f, -0.7f, 0.21f));
            c.Erase(G.Circle(-0.205f, -0.9f, 0.13f));
            c.Erase(G.Circle(0.205f, -0.9f, 0.13f));
            c.Erase(G.Ellipse(-0.22f, 0.24f, 0.13f, 0.19f));
            c.Erase(G.Ellipse(0.22f, 0.24f, 0.13f, 0.19f));
            c.Pop();
        }

        private static void CloudRing(GlyphCanvas c)
        {
            c.Push(0f, 0.04f, 0.6f);
            Cloud(c);
            c.Pop();
            for (int i = 0; i < 12; i++)
            {
                c.Paint(G.Arc(0f, 0f, 0.84f, i * 30f + 6f, i * 30f + 22f, 0.09f));
            }
        }

        private static void Recharge(GlyphCanvas c)
        {
            const float radius = 0.6f;
            c.Paint(G.Arc(0f, 0f, radius, 62f, 328f, 0.13f));
            // Punta de flecha al final del arco (sentido antihorario).
            float angle = 328f * Pi / 180f;
            float px = radius * (float)Math.Cos(angle), py = radius * (float)Math.Sin(angle);
            float tx = -(float)Math.Sin(angle), ty = (float)Math.Cos(angle);
            float nx = (float)Math.Cos(angle), ny = (float)Math.Sin(angle);
            c.Paint(G.Poly(
                px + tx * 0.26f, py + ty * 0.26f,
                px + nx * 0.2f - tx * 0.04f, py + ny * 0.2f - ty * 0.04f,
                px - nx * 0.2f - tx * 0.04f, py - ny * 0.2f - ty * 0.04f));
            c.Push(0f, 0.02f, 0.36f);
            Cloud(c);
            c.Pop();
        }

        private static void Downpour(GlyphCanvas c)
        {
            // Un nubarrón del que caen tres balas de punta.
            c.Paint(G.Circle(-0.42f, 0.36f, 0.32f));
            c.Paint(G.Circle(0f, 0.52f, 0.4f));
            c.Paint(G.Circle(0.44f, 0.36f, 0.32f));
            c.Paint(G.Box(0f, 0.2f, 0.62f, 0.17f, 0.1f));
            for (int i = -1; i <= 1; i++)
            {
                c.Push(0.46f * i, i == 0 ? -0.56f : -0.36f, 0.42f, 180f);
                BulletShape(c);
                c.Pop();
            }
        }

        private static void Moon(GlyphCanvas c)
        {
            c.Paint(G.Circle(-0.1f, 0f, 0.68f));
            c.Erase(G.Circle(0.22f, 0.17f, 0.58f));
            c.Paint(G.Star(0.5f, -0.4f, 4, 0.2f, 0.05f));
            c.Paint(G.Star(0.66f, 0.46f, 4, 0.13f, 0.035f));
        }

        private static void Frost(GlyphCanvas c)
        {
            // Copo de escarcha: seis brazos con sus púas.
            for (int i = 0; i < 6; i++)
            {
                c.Push(0f, 0f, 1f, 60f * i);
                c.Paint(G.Taper(0f, 0f, 0f, 0.9f, 0.17f, 0.1f));
                c.Paint(G.Line(0f, 0.42f, -0.25f, 0.68f, 0.11f));
                c.Paint(G.Line(0f, 0.42f, 0.25f, 0.68f, 0.11f));
                c.Pop();
            }

            c.Paint(G.Circle(0f, 0f, 0.2f));
        }

        private static void Breath(GlyphCanvas c)
        {
            c.Paint(G.Path(0.1f, -0.8f, 0.4f, 0.16f, 0.4f));
            c.Paint(G.Arc(0.16f, 0.6f, 0.2f, -90f, 160f, 0.1f));
            c.Paint(G.Path(0.1f, -0.88f, 0.02f, 0.5f, 0.02f));
            c.Paint(G.Arc(0.5f, 0.22f, 0.2f, -90f, 170f, 0.1f));
            c.Paint(G.Path(0.1f, -0.7f, -0.36f, 0.06f, -0.36f));
            c.Paint(G.Arc(0.06f, -0.56f, 0.2f, -170f, 90f, 0.1f));
        }

        private static void Doom(GlyphCanvas c)
        {
            // La calavera y la onda que sale de ella, con puntas hacia fuera.
            c.Push(0f, 0f, 0.52f);
            Skull(c);
            c.Pop();
            c.Paint(G.Ring(0f, 0f, 0.64f, 0.09f));
            for (int i = 0; i < 8; i++)
            {
                c.Push(0f, 0f, 1f, 45f * i);
                c.Paint(G.Poly(-0.14f, 0.7f, 0.14f, 0.7f, 0f, 0.97f));
                c.Pop();
            }
        }

        private static void SevenShadows(GlyphCanvas c)
        {
            // Siete sombras que salen en abanico de la empuñadura, afiladas por los dos lados.
            for (int i = -3; i <= 3; i++)
            {
                float angle = i * 19f * Pi / 180f;
                float x = (float)Math.Sin(angle), y = (float)Math.Cos(angle);
                float tip = 1.62f - 0.19f * Math.Abs(i);
                float belly = tip * 0.68f;
                c.Paint(G.Taper(0.4f * x, -0.78f + 0.4f * y, belly * x, -0.78f + belly * y, 0.05f, 0.17f));
                c.Paint(G.Taper(belly * x, -0.78f + belly * y, tip * x, -0.78f + tip * y, 0.17f, 0.02f));
            }

            c.Paint(G.Box(0f, -0.55f, 0.24f, 0.05f, 0.03f)); // Guarda.
            c.Paint(G.Box(0f, -0.76f, 0.09f, 0.18f, 0.05f)); // Mango.
        }

        private static void Plague(GlyphCanvas c)
        {
            // El báculo del modelo, en diagonal: dos dedos de hueso que se cierran sobre el cristal, calavera, mango con aros y punta.
            c.Push(-0.02f, -0.02f, 1.04f, -38f);
            for (int side = -1; side <= 1; side += 2)
            {
                c.Paint(G.Curve(side * 0.08f, 0.2f, side * 0.56f, 0.34f, side * 0.5f, 0.84f, side * 0.1f, 1.02f, 0.15f, 0.03f));
                c.Paint(G.Circle(side * 0.39f, 0.56f, 0.085f));          // Nudillo.
            }

            c.Paint(G.Poly(0f, 0.9f, 0.16f, 0.66f, 0f, 0.42f, -0.16f, 0.66f)); // Cristal.
            c.Paint(G.Circle(0f, 0.16f, 0.19f));                         // Calavera.
            c.Paint(G.Box(0f, -0.02f, 0.11f, 0.08f, 0.02f));
            c.Erase(G.Circle(-0.08f, 0.13f, 0.055f));
            c.Erase(G.Circle(0.08f, 0.13f, 0.055f));
            c.Paint(G.Box(0f, -0.45f, 0.075f, 0.42f, 0f));               // Mango.
            c.Paint(G.Box(0f, -0.2f, 0.14f, 0.045f, 0.02f));             // Aros.
            c.Paint(G.Box(0f, -0.76f, 0.14f, 0.045f, 0.02f));
            c.Paint(G.Poly(-0.09f, -0.8f, 0.09f, -0.8f, 0f, -1.06f));    // Punta.
            c.Pop();
        }

        /// <summary>Alma: una llama con la punta torcida. Hueca con un núcleo, o maciza.</summary>
        public static void Soul(GlyphCanvas c, bool hollow)
        {
            c.Paint(G.Circle(0f, -0.3f, 0.46f));
            c.Paint(G.Curve(0f, -0.3f, 0.5f, 0.06f, -0.16f, 0.4f, 0.12f, 0.9f, 0.9f, 0.01f));
            if (!hollow)
            {
                return;
            }

            c.Erase(G.Circle(0f, -0.32f, 0.26f));
            c.Erase(G.Curve(0f, -0.32f, 0.26f, -0.08f, -0.08f, 0.1f, 0.06f, 0.36f, 0.5f, 0.01f));
            c.Paint(G.Circle(0f, -0.34f, 0.11f));
        }

        private static void Chalice(GlyphCanvas c)
        {
            c.Paint(G.Circle(0f, 0.18f, 0.52f));
            c.Erase(G.Box(0f, 0.7f, 0.8f, 0.52f));
            c.Paint(G.Box(0f, 0.2f, 0.58f, 0.065f, 0.03f));
            c.Paint(G.Taper(0f, -0.26f, 0f, -0.62f, 0.13f, 0.08f));
            c.Paint(G.Circle(0f, -0.3f, 0.1f));
            c.Paint(G.Ellipse(0f, -0.68f, 0.38f, 0.1f));
            // Rebosa de almas.
            c.Push(0f, 0.56f, 0.4f);
            Soul(c, false);
            c.Pop();
        }

        private static void Crown(GlyphCanvas c)
        {
            c.Paint(G.Poly(-0.66f, -0.32f, -0.76f, 0.44f, -0.36f, 0.06f, 0f, 0.62f, 0.36f, 0.06f, 0.76f, 0.44f, 0.66f, -0.32f));
            c.Paint(G.Box(0f, -0.48f, 0.7f, 0.13f, 0.04f));
            c.Paint(G.Circle(-0.76f, 0.5f, 0.1f));
            c.Paint(G.Circle(0f, 0.7f, 0.11f));
            c.Paint(G.Circle(0.76f, 0.5f, 0.1f));
            c.Erase(G.Box(0f, -0.33f, 0.72f, 0.025f));
            c.Erase(G.Circle(-0.36f, -0.48f, 0.06f));
            c.Erase(G.Circle(0f, -0.48f, 0.07f));
            c.Erase(G.Circle(0.36f, -0.48f, 0.06f));
        }

        private static void Aura(GlyphCanvas c)
        {
            c.Paint(G.Circle(0f, 0f, 0.18f));
            c.Paint(G.Ring(0f, 0f, 0.44f, 0.1f));
            for (int i = 0; i < 12; i++)
            {
                c.Paint(G.Arc(0f, 0f, 0.76f, i * 30f + 5f, i * 30f + 23f, 0.09f));
            }
        }

        private static void Footsteps(GlyphCanvas c)
        {
            Foot(c, -0.34f, -0.32f, 14f);
            Foot(c, 0.34f, 0.36f, -10f);
        }

        private static void Foot(GlyphCanvas c, float x, float y, float degrees)
        {
            c.Push(x, y, 1.3f, degrees);
            c.Paint(G.Ellipse(0f, 0.02f, 0.15f, 0.24f));
            c.Paint(G.Ellipse(0f, -0.32f, 0.12f, 0.11f));
            c.Paint(G.Circle(-0.1f, 0.33f, 0.06f));
            c.Paint(G.Circle(0.01f, 0.37f, 0.055f));
            c.Paint(G.Circle(0.1f, 0.33f, 0.05f));
            c.Paint(G.Circle(0.17f, 0.25f, 0.04f));
            c.Pop();
        }

        private static void Chevrons(GlyphCanvas c)
        {
            c.Paint(G.Path(0.18f, -0.66f, 0.54f, -0.14f, 0f, -0.66f, -0.54f));
            c.Paint(G.Path(0.18f, 0f, 0.54f, 0.52f, 0f, 0f, -0.54f));
        }

        private static void Crowd(GlyphCanvas c)
        {
            c.Paint(G.Ring(0f, 0f, 0.8f, 0.08f));
            Figure(c, 0f, 0.16f, 1f);
            Figure(c, -0.36f, -0.26f, 0.82f);
            Figure(c, 0.36f, -0.26f, 0.82f);
        }

        private static void Figure(GlyphCanvas c, float x, float y, float scale)
        {
            c.Push(x, y, scale);
            c.Paint(G.Circle(0f, 0.2f, 0.13f));
            c.Paint(G.Ellipse(0f, -0.2f, 0.23f, 0.22f));
            c.Erase(G.Box(0f, -0.43f, 0.3f, 0.12f));
            c.Pop();
        }

        private static void Bell(GlyphCanvas c)
        {
            // Campana de bronce (cúpula redonda, falda que se abre) rajada: ya no suena.
            c.Paint(G.Circle(0f, 0.26f, 0.42f));
            c.Paint(G.Poly(-0.42f, 0.26f, 0.42f, 0.26f, 0.5f, -0.18f, 0.76f, -0.46f, -0.76f, -0.46f, -0.5f, -0.18f));
            c.Paint(G.Box(0f, -0.5f, 0.8f, 0.08f, 0.04f));
            c.Paint(G.Circle(0f, -0.72f, 0.14f));
            c.Paint(G.Ring(0f, 0.78f, 0.12f, 0.08f));
            c.Erase(G.Path(0.07f, 0.12f, 0.6f, -0.06f, 0.26f, 0.12f, -0.02f, -0.06f, -0.38f));
        }

        private static void Lock(GlyphCanvas c)
        {
            c.Paint(G.Arc(0f, 0.2f, 0.3f, 0f, 180f, 0.13f));
            c.Paint(G.Line(-0.3f, 0.2f, -0.3f, -0.02f, 0.13f));
            c.Paint(G.Line(0.3f, 0.2f, 0.3f, -0.02f, 0.13f));
            c.Paint(G.Box(0f, -0.3f, 0.48f, 0.36f, 0.08f));
            c.Erase(G.Circle(0f, -0.22f, 0.1f));
            c.Erase(G.Taper(0f, -0.24f, 0f, -0.5f, 0.1f, 0.07f));
        }

        private static void Close(GlyphCanvas c)
        {
            c.Paint(G.Line(-0.5f, -0.5f, 0.5f, 0.5f, 0.15f));
            c.Paint(G.Line(-0.5f, 0.5f, 0.5f, -0.5f, 0.15f));
        }
    }
}
