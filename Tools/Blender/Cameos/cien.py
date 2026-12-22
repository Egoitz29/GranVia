"""Los 92 cameos que faltan hasta 100. Solo renders: no exporta nada al proyecto."""
import os
AQUI = os.path.dirname(os.path.abspath(__file__)) if '__file__' in globals() else '.'
exec(open(os.path.join(AQUI, 'cameos.py'), encoding='utf8').read().split("rig = base.load('Peaton')")[0])
exec(open(os.path.join(AQUI, 'piezas.py'), encoding='utf8').read())
BASE.update(banda='F6F3EC', flor='C8453A')
LISTA = []
def C(grupo, nombre, nombres, *extra, **col):
    corto = {'T': 'Ojos_Tranquilos', 'S': 'Ojos_Susto', 'P': 'Ojos_Pestanas', 'cr': 'Cejas_Rectas', 'ce': 'Cejas_Enfadadas', 'cp': 'Cejas_Preocupadas', 'cb': 'Cejas_Pobladas', 'n': 'Nariz_Patata', 'nl': 'Nariz_Larga', 'nc': 'Nariz_Chata', 'bs': 'Boca_Seria', 'bo': 'Boca_Sonrisa', 'bm': 'Boca_Morro', 'co': 'Pelo_Corto', 'ca': 'Coronilla_Pelo', 'pan': 'Piernas_Pantalon', 'pit': 'Piernas_Pitillo', 'cor': 'Piernas_Corto', 'med': 'Piernas_Medias', 'za': 'Zapatos_Zapato', 'de': 'Zapatos_Deportiva', 'bt': 'Zapatos_Bota', 'pap': 'Cara_Papada', 'fl': 'Pelo_Flequillo', 'mel': 'Pelo_Melena', 'mo': 'Pelo_Mono', 'af': 'Pelo_Afro', 'cre': 'Pelo_Cresta', 'big': 'Barba_Bigote', 'man': 'Barba_Manillar', 'per': 'Barba_Perilla', 'pob': 'Barba_Poblada', 'red': 'Gafas_Redondas', 'sol': 'Gafas_Sol', 'traje': 'Torso_Traje', 'jer': 'Torso_Jersey', 'sud': 'Torso_Sudadera', 'polo': 'Torso_Polo', 'cua': 'Torso_Cuadros', 'mar': 'Torso_Marinera', 'abr': 'Torso_Abrigo', 'buf': 'Extra_Bufanda', 'gorra': 'Sombrero_Gorra', 'gorro': 'Sombrero_Gorro', 'boina': 'Sombrero_Boina', 'chis': 'Sombrero_Chistera', 'pana': 'Sombrero_Panama', 'pam': 'Sombrero_Pamela', 'ore': 'Orejas_Grandes'}
    if 'piel' in col:
        a, c = [int(col['piel'][i:i + 2], 16) for i in (0, 2, 4)], (200, 84, 78)
        col.setdefault('nariz', ''.join('%02X' % round(x + (y - x) * .30) for x, y in zip(a, c)))
        if 'med' in nombres.split(): col.setdefault('media', col['piel'])
    partes = L(*[corto[k] for k in nombres.split()], *extra)
    if any(getattr(q, 'larga', False) for q in partes): partes = [piernas_bajas if q is P['Piernas_Medias'] else q for q in partes]
    partes = [pestanas if q is P['Ojos_Pestanas'] else q for q in partes]
    partes.sort(key=lambda q: q is not P['Torso_Camisa'])     # Los tirantes se apoyan en la camisa: antes que la cabeza.
    LISTA.append((nombre, partes, col, grupo))
CL, ME, MO, NE = 'EEBF98', 'D69E70', '8D5A3D', '5C3A2A'     # Pieles
NG, CA, RU, BL, GR = '1C191B', '4A2F22', 'D9B06A', 'E8E4DA', '9E9A94'     # Pelos
F = lambda *a, **k: (camiseta(*a, **k), piernas_futbol)
corto_blanco = dict(piernas='F6F3EC')

G = 'Fútbol'
C(G, 'Diego Maradono', 'S ce n bo de', rizado(1.70, .050), *F('10', 'v'), piel=ME, pelo=NG, zapato=NG)
C(G, 'Neimar Chiquitito', 'T cr nc bo cre co de', *F('10'), piel=ME, pelo=RU, torso='F2CF3B', torso2='3F7A5A', piernas='2F5AA8', numero='3F7A5A', zapato='D98A9A')
C(G, 'Kilian Embalé', 'T cr nc co ca de', sonrisa_grande, *F('10'), piel=MO, pelo=NG, torso='22366E', torso2='C8453A', piernas='F6F3EC', media='C8453A', numero='F6F3EC', zapato='E0A04F')
C(G, 'Andrés Ingesta', 'S cp nl bs co de', *F('6'), piel='F6D6BC', pelo='6B4A38', torso='C22F32', torso2='E8C04A', piernas='22366E', media='22366E', numero='F2CF3B')
C(G, 'Íker Casitas', 'T cr nl bs de', barba_corta, tupe(.08), *F('1', None, 'larga'), guantes, piel=CL, pelo=CA, torso='8DB359', torso2='2F2A2E', numero='1F2840', guante='E0A04F')
C(G, 'Zinedón Zidano', 'T ce nl bs de', *F('5'), piel=ME, pelo=NG, torso2='6C5A9C', piernas='F6F3EC')
C(G, 'Deivid Bekan', 'T cr nl bo de', barba_corta, tupe(.11), *F('7'), piel=CL, pelo='B98545', torso='C22F32', torso2='F6F3EC', piernas='F6F3EC', media=NG, numero='F6F3EC')
C(G, 'Ronaldiño Gauchón', 'S cp n per de', sonrisa_grande, rizado(1.55, .044), cinta_pelo, coleta_atras, *F('10', 'v'), piel=MO, pelo=NG, torso='A32A3C', raya='2B4C9B', torso2='E8C04A', piernas='2B4C9B', media='2B4C9B', numero='F2CF3B')
C(G, 'Peleé', 'S cr n bo co ca de', *F('10'), piel=NE, pelo=NG, torso='F2CF3B', torso2='3F7A5A', piernas='3E63A0', numero='3F7A5A', zapato=NG)
C(G, 'Erlin Jalando', 'T ce nl bs mo co ca de', *F('9'), piel='F6D6BC', pelo='EBD08A', torso='8CC4E8', torso2='F6F3EC', piernas='F6F3EC', media='8CC4E8', acento='1F2840')
C(G, 'Alesia Botellas', 'P cr nc bo co ca de', coleta_atras, cinta_pelo, *F('11', 'v'), piel=CL, pelo='A8703E', torso='A32A3C', raya='2B4C9B', torso2='E8C04A', piernas='2B4C9B', media='2B4C9B', numero='F2CF3B', banda='D98A9A')
C(G, 'Aitana Bombatí', 'P cr nc bo co ca de Pelo_Coleta'.replace('Pelo_Coleta', 'mo'), *F('6'), piel=CL, pelo=CA, torso='C22F32', torso2='E8C04A', piernas='22366E', numero='F2CF3B', acento='F2CF3B')
C(G, 'Carles Puyazo', 'S ce n bs de', rizado(1.52, .056), *F('5', 'v'), piel=ME, pelo=CA, torso='A32A3C', raya='2B4C9B', torso2='E8C04A', piernas='2B4C9B', media='2B4C9B', numero='F2CF3B')

G = 'Deporte'
C(G, 'Rafa Nadar', 'T ce nl bs cor de', melena_atras, cinta_pelo, camiseta('', None, 'sin'), raqueta, piel=ME, pelo=CA, torso='5FB39A', torso2='F6F3EC', piernas='F1EBDD', acento='E0A04F')
C(G, 'Róyer Federal', 'T cr n bo ca cor de', melena_atras, cinta_pelo, 'Torso_Polo', raqueta, piel=CL, pelo=CA, torso='F6F3EC', torso2='D9A63E', piernas='F1EBDD', acento='C8453A', banda='C8453A')
C(G, 'Serena Güilians', 'P ce nc bo med de', rizado(1.52, .058), cinta_pelo, falda(.74, .285, 'sin'), raqueta, piel=MO, pelo='7A4E36', torso='D9548A', torso2='2F2A2E', acento='2F2A2E', banda='2F2A2E', boca='A83248')
C(G, 'Carlos Alcatraz', 'S cr n bo co ca cor de', camiseta('', 'h', 'sin'), raqueta, piel=ME, pelo=CA, torso='E2603A', raya='F2CF3B', torso2='6E2A4A', piernas='6E2A4A', acento='F6F3EC')
C(G, 'Maikel Yordano', 'T cr nc bo cor de', camiseta('23', None, 'sin'), aros, piel=NE, pelo=NG, torso='C22F32', torso2=NG, piernas='C22F32', numero='F6F3EC', zapato=NG)
C(G, 'Lebrón Jaimito', 'T ce nc bs co cor de', barba_corta, cinta_pelo, camiseta('6', None, 'sin'), piel=NE, pelo=NG, torso='F0B83A', torso2='5E3A8A', piernas='F0B83A', numero='5E3A8A', zapato='5E3A8A')
C(G, 'Pau Gasoil', 'S cp nl bs pob cor de', melena_atras, camiseta('16', None, 'sin'), piel=CL, pelo=CA, torso='5E3A8A', torso2='F0B83A', piernas='5E3A8A', numero='F0B83A')
C(G, 'Estefan Currículum', 'P cr nc bo per co ca cor de'.replace('P', 'T'), camiseta('30', None, 'sin'), piel='B07650', pelo=NG, torso='2B4C9B', torso2='F0B83A', piernas='2B4C9B', numero='F0B83A', zapato='F0B83A')
C(G, 'Maik Taifón', 'T ce nc bs co ca cor bt', torso_desnudo, guantes_boxeo, piel=MO, pelo=NG, piernas=NG, guante='C22F32', zapato=NG, camisa=NG)
C(G, 'Usáin Voltio', 'S cr nc co ca cor de', sonrisa_grande, camiseta('', 'h', 'sin'), medalla, piel=NE, pelo=NG, torso='F2CF3B', raya='2F8A52', torso2='2F8A52', piernas='2F8A52', acento='2F8A52', zapato='D9A63E')
C(G, 'Fernando Alonsio', 'T cb n bs co de', barba_corta, 'Sombrero_Gorra', mono(), piel=ME, pelo=CA, torso='1F6B57', torso2='154A3E', raya='C6E04A', sombrero='1F6B57', cinta='C6E04A')
C(G, 'Luis Jamilton', 'T cr nc bs de', barba_corta, mechones(11, .34, .019), mono(), aros, piel=MO, pelo=NG, torso='C22F32', torso2='8A1F26', raya='F2CF3B')
C(G, 'Taiguer Güz', 'T cr nc bo co pan de'.replace('Taiguer', ''), 'Torso_Polo', 'Sombrero_Gorra', palo_golf, piel='B07650', pelo=NG, torso='C22F32', torso2='8A1F26', piernas='2A2A2E', sombrero=NG, cinta=NG, gafa='9E9A94')
C(G, 'Brus Lío', 'T ce nc bs ca de fl', mono('lados'), piel='E7B989', pelo=NG, torso='F2CF3B', torso2='F2CF3B', raya=NG, zapato='F2CF3B')
C(G, 'Miguel Indurón', 'T cb nl bo co cor de', camiseta('', None), gorra_ciclista, piel=ME, pelo=NG, torso='F2CF3B', torso2='2F5AA8', piernas=NG, sombrero='F6F3EC', cinta='2F5AA8')

G = 'Internet'
C(G, 'Ibai Llanuras', 'S cr n bo co ca pit de', barba_corta, 'Torso_Sudadera', micro, piel=CL, pelo=CA, torso='6C4AA8', torso2='4C3380', piernas='2F3542')
C(G, 'El Rubioso', 'S cp n bo pit de', tupe(.12, .2), 'Torso_Camiseta', piel='F6D6BC', pelo='E3BD66', torso='2A2A2E', torso2='4FA3B8', piernas='3F5577')
C(G, 'Aurón Pausa', 'T cr nl bs ca co pit de', barba_corta, 'Torso_Camiseta', piel=CL, pelo=NG, torso='4A4C55', torso2='2F2A2E', piernas='2F3542')
C(G, 'El Gref Gref', 'S cr n bo co pit de', 'Sombrero_Gorra', camiseta('', 'm'), piel=CL, pelo=CA, torso='2F5AA8', raya='F2CF3B', torso2=NG, sombrero='F2CF3B', cinta=NG, piernas='2A2A2E')
C(G, 'Berenjetta 777', 'T cr n bo pit de', barba_corta, tupe(.10), camiseta('7'), piel=ME, pelo=CA, torso='7A3FA8', torso2='4C2470', numero='F6F3EC', piernas='2F3542')
C(G, 'Quillo Juan', 'S cp nl bo pob co ca cor de', 'Torso_Cuadros', piel=ME, pelo=CA, torso='3F7A5A', torso2='CF9B5C', boton='22443A', piernas='B4A386')
C(G, 'Míster Bestia', 'S cr n co ca pit de', bigote_fino, sonrisa_grande, 'Torso_Sudadera', piel=CL, pelo=CA, torso='4FA8D8', torso2='D9548A', piernas='2A2A2E', zapato='D9548A')
C(G, 'Piu Di País', 'T cr nl bo pob pit de', tupe(.09), 'Torso_Camiseta', gafas(False), piel='F6D6BC', pelo='B98545', torso=NG, torso2='C22F32', piernas='3F5577')
C(G, 'Cabi Lamento', 'S cp nc bs co ca pit de', camiseta('', None), piel=NE, pelo=NG, torso='F1EBDD', torso2='2F5AA8', piernas='2F5AA8')
C(G, 'Saladeida', 'P cr nc sol pit bt', labios, melena_ondas, americana, piel=CL, pelo='B98545', torso='D98A9A', torso2='C06A7E', piernas='3F5577', gafa=NG, boca='B83A4A')
C(G, 'María Bombo', 'P cr nc bo med za', melena_ondas, falda(.50, .29, 'larga'), flor_lado, piel=CL, pelo='7A4E30', torso='F1E3CC', torso2='C9A878', acento='A8754B', flor='D98A9A', boca='B85A58', zapato='A8754B')

G = 'Música'
C(G, 'Madoña', 'P ce nc pit bt', labios, rizado(1.60, .052), americana, collar_oro, micro, piel='F6D6BC', pelo='EBCB78', torso='2A2A2E', torso2='C22F32', piernas=NG, boca='C22F32', raya='D9A63E', camisa='2A2A2E', gafa=GR)
C(G, 'Rosalina', 'P cr nl bt pit', labios, 'Pelo_Melena', 'Coronilla_Pelo', chaqueta_fredi, aros, micro, piel=ME, pelo='2A1C1C', torso='C22F32', torso2=NG, camisa='C22F32', piernas=NG, boca='A8283A', gafa=GR)
C(G, 'Chaquira', 'P cr nc bo med bt', melena_ondas, rizado(1.55, .058), falda(.62, .27, 'sin', True), micro, piel=ME, pelo='E0B04F', torso='C98A2E', torso2='8A5A1E', acento='E8CE94', gafa=GR)
C(G, 'Bad Bonito', 'T cr nc bs sol co pit de', barba_corta, 'Sombrero_Gorro', 'Torso_Sudadera', aros, piel=ME, pelo=NG, torso='E8A0B8', torso2='8DB359', sombrero='8DB359', cinta='F2CF3B', piernas='F1EBDD', gafa='C22F32')
C(G, 'Tailor Suif', 'P cr nl med bt fl ca', labios, falda(.72, .27, 'larga', True), micro, piel='F6D6BC', pelo='E3C07A', torso='5B7FC9', torso2='BFD4F2', acento='E8CE94', boca='C22F32', zapato='5B7FC9', gafa=GR)
C(G, 'Bionsé', 'P ce nc bo med bt', melena_ondas, rizado(1.45, .058), falda(.24, .30, 'sin', True), aros, micro, piel='A56E48', pelo='C99A52', torso='D9A63E', torso2='F0D58A', acento='F6E3A0', boca='A83248', gafa=GR)
C(G, 'Leidi Gagá', 'P ce nl sol med bt fl ca', labios, falda(.66, .34, 'larga'), 'Sombrero_Pamela', piel='F6D6BC', pelo='F1E2B4', torso='D94A8A', torso2='4FC0C8', acento='4FC0C8', sombrero='D94A8A', cinta='4FC0C8', gafa=NG, boca='C22F32')
C(G, 'Elton Yon', 'S cp n bo pan za', gafas_grandes, tupe(.05), 'Torso_Traje', piel='F6D6BC', pelo='B5703A', torso='E0568A', torso2='F2CF3B', acento='4FC0C8', piernas='6C4AA8', gafa='E98AC0', zapato='F6F3EC')
C(G, 'Deivid Bogüi', 'S cr nl bs bt', tupe(.13), tatuaje_rayo, mono('lados'), piel='F8DEC8', pelo='D9542E', torso='3E63A0', torso2='C22F32', raya='E8C04A', acento='D3222C', zapato='C22F32')
C(G, 'Bob Marlín', 'T cr nc bo pob pit de', mechones(13, .50, .024, arriba=False), 'Sombrero_Gorro', 'Torso_Camiseta', guitarra, piel=MO, pelo='2A1C18', torso='3F8A4E', torso2='F2CF3B', sombrero='C22F32', cinta='F2CF3B', piernas='5B7596')
C(G, 'Yimi Jendrix', 'T cr nc bs man af bt', cinta_pelo, casaca(False), 'Piernas_Pantalon', guitarra, piel=MO, pelo=NG, torso='A8323A', raya='5E3A8A', piernas='5E3A8A', banda='E0568A', bolso='F1EBDD', zapato=NG)
C(G, 'Eslash de Emergencia', 'sol n bs chis pit bt', rizado(1.46, .062, False), americana, guitarra, aros, piel=ME, pelo=NG, torso='221E24', torso2='3A3842', camisa='4A4C55', piernas=NG, sombrero=NG, cinta='9E9A94', gafa=NG, bolso='C9702E', boca='70222A')
C(G, 'Mik Yáguar', 'S cr nl ca pit za', morrazos, melena_atras, 'Torso_Camiseta', micro, piel=CL, pelo=CA, torso='C22F32', torso2=NG, piernas='F6F3EC', boca='C2323E', gafa=GR)
C(G, 'Rafael Escandaloso', 'T cb nl bo pan za', tupe(.07), americana, micro, piel=ME, pelo=CA, torso=NG, torso2='2F2A2E', camisa='2A2A2E', piernas=NG, gafa=GR)
C(G, 'Julio Catedrales', 'T cr nl co ca pan za', sonrisa_grande, americana, micro, piel='C07A48', pelo=CA, torso='F1EBDD', torso2='D9D0BC', camisa='8CB4D8', piernas='F1EBDD', zapato='A8754B', gafa=GR)
C(G, 'Lola Floreros', 'P ce nl bo med za ca mo', falda(.26, .29, 'corta', True), volantes, lunares, flor_lado, aros, piel=ME, pelo=NG, torso='C22F32', torso2='F6F3EC', acento='C22F32', flor='E8404A', boca='B02030', zapato='C22F32')
C(G, 'Camarón de la Barra', 'T cp nl bs pan bt', barba_corta, rizado(1.50, .056), americana, collar_oro, piel=ME, pelo='7A4426', torso='4A3A2E', torso2='6A5442', camisa='F1EBDD', piernas='2F2A2E', raya='D9A63E')
C(G, 'Eimi Güainjáus', 'P ce nl med za', labios, colmena, flor_lado, falda(.66, .23, 'sin', True), aros, micro, piel='EEC6A6', pelo=NG, torso='2A2A2E', torso2='C22F32', acento='C22F32', boca='C22F32', gafa=GR)
C(G, 'Volfi Mozárez', 'S cr nl bo med za', peluca(), casaca(), batuta, piel='F6D6BC', pelo='F1EDE2', torso='B8323A', raya='E8C98A', media='F6F3EC', zapato=NG)
C(G, 'Ludo Betún', 'S ce n bs pan bt', pelo_puas(3, .10, .06), casaca(False, False), 'Extra_Bufanda', batuta, piel=CL, pelo='8E8880', torso='2F3A5A', raya='D9CDB4', bufanda='C22F32', acento='8A1F26', piernas='4A4C55')
C(G, 'Alasca', 'P ce nl bt pit ca', labios, 'Pelo_Melena', americana, aros, piel='F8DEC8', pelo='C2281E', torso=NG, torso2='6C4AA8', camisa='6C4AA8', piernas=NG, boca='8A1F3A')

G = 'Arte y ciencia'
C(G, 'Pablo Picazo', 'S ce n bs co cor za', 'Torso_Marinera', pincel, piel=ME, pelo='E4E0D6', torso='2F4A7D', piernas='F1EBDD', acento='2F5AA8')
C(G, 'Vicente Van Gol', 'S cp nl bs pob co pan bt', 'Sombrero_Panama', americana, pincel, piel='F6D6BC', pelo='C8642A', torso='3E63A0', torso2='5B7FC9', camisa='D8E0C8', sombrero='E3C26A', cinta='B98A3A', piernas='6A4E3B', acento='F2CF3B')
C(G, 'Frida Calor', 'P cr n bs med za ca mo', uniceja, bigote_fino, flores, falda(.20, .31, 'corta'), 'Extra_Bufanda', aros, piel=ME, pelo=NG, torso='2F6A5A', torso2='E0A04F', acento='C22F32', bufanda='B8324A', flor='D9406A', boca='B02A38')
C(G, 'Diego Velázqueso', 'T cr nl bs man pan bt', melena_ondas, bigote_dale, gorguera, casaca(False, False), pincel, piel=CL, pelo=NG, torso='26242A', raya='3A3842', oro='5A5A62', piernas='26242A')
C(G, 'Andi Guarjol', 'T cr nl bs red fl pit za', pelo_puas(3, .08, .05), 'Torso_Jersey', piel='F8E2D0', pelo='F1EDE2', torso='26242A', torso2='26242A', acento='E0568A', piernas='3F5577', gafa='C22F32')
C(G, 'Leonardo Da Vino', 'T cb nl bs mel med za', barba_larga(1.24), 'Sombrero_Boina', falda(.16, .27, 'larga'), pincel, piel=CL, pelo='D2CEC6', torso='8A3A3A', torso2='D9A63E', acento='5E3A26', sombrero='6E2A2E')
C(G, 'Miguel de Cervezas', 'T cr nl bs man per co ca pan bt', gorguera, casaca(False, False), pluma, piel=CL, pelo='8A5A34', torso='2F2A2E', raya='4A4C55', oro='9E8A5A', piernas='3D3238')
C(G, 'Guillermo Chispir', 'S cr nl bs per', bigote_fino, melena_calva, gorguera, casaca(False, False), 'Piernas_Medias', 'Zapatos_Zapato', pluma, piel='F0CBAA', pelo='5C3824', torso='7A2A3A', raya='D9A63E', media='3D3238')
C(G, 'Paco de Quevedazo', 'T ce n bs red man per pan bt ca', melena_ondas, casaca(False, True), pluma, piel=CL, pelo='3B2A22', torso='26242A', raya='26242A', oro='5A5A62', acento='C22F32', piernas='26242A', gafa=NG)
C(G, 'Isaac Niutrón', 'T cr nl bs med za', peluca(True), casaca(), piel='F0CBAA', pelo='D8CFC0', torso='7A5A34', raya='C9B48A', media='F6F3EC')
C(G, 'María Curri', 'P cp nc bs med za ca mo co', falda(.20, .27, 'larga'), matraz, piel='F6D6BC', pelo='8E7A60', torso='34323A', torso2='5A5A62', acento='34323A', raya='7AE07A')
C(G, 'Nicola Tecla', 'T cr nl bs co ca pan za', bigote_fino, traje_pajarita, bombilla, piel=CL, pelo=NG, torso='4A4C55', torso2='6A6C75', acento=NG, piernas='34363E', hebilla='F8E48A')
C(G, 'Santiago Ramón y Cajón', 'T cb n bs pob co pan za', abrigo_largo, matraz, piel=CL, pelo='CFCAC0', torso='F1F1EC', torso2='D4D8DC', boton='9E9A94', piernas='4A4C55', raya='8A5AC8')
C(G, 'Segismundo Froid', 'T ce nl bs red pob co pan za', 'Torso_Traje', piel=CL, pelo='DAD6CE', torso='6A5A4A', torso2='8A7862', acento='3D3238', piernas='5A4C3E', gafa=NG)
C(G, 'Antoni Gaudín', 'S cp n bs pob co pan za', 'Sombrero_Bombin', 'Torso_Traje', 'Extra_Bufanda', piel=CL, pelo='EAE6DC', torso='4A4238', torso2='62584A', bufanda='4FA3B8', acento='E0A04F', sombrero='2F2A2E', piernas='3A342C')

G = 'Historia'
C(G, 'Napoleón Bonapastel', 'T ce nl bs co med bt', bicornio, casaca(True, False), piel='F0CBAA', pelo=CA, torso='26386E', raya='F6F3EC', media='F6F3EC', sombrero='1F1D22', zapato=NG, acento='C22F32')
C(G, 'Cleopatera', 'P cr nl med za fl ca', labios, diadema, collar_oro, falda(.18, .26, 'sin'), aros, piel='C98E5A', pelo=NG, torso='F6F3EC', torso2='D9A63E', acento='D9A63E', raya='2F8AA8', boca='A8283A', zapato='D9A63E')
C(G, 'Julio Césped', 'T cr nl bs med za co ca', laurel, tunica, piel=ME, pelo='6B4A38', torso='F6F3EC', torso2='F6F3EC', acento='A8283A', banda='D9A63E', zapato='8A5A34')
C(G, 'Gengis Can', 'T ce nc bs per bt', bigote_dale, 'Pelo_Corto', gorro_pieles, abrigo_largo, 'Piernas_Pantalon', piel='D6A070', pelo=NG, torso='7A4A2A', torso2='B07A44', sombrero='8A3A2A', bufanda='5A4030', piernas='3D3238')
C(G, 'Isabel la Catódica', 'P cr nc bs mel ca med za', corona, collar_oro, falda(.16, .32, 'larga'), piel='F6D6BC', pelo='B5733E', torso='7A2438', torso2='D9A63E', acento='D9A63E', raya='3F7A5A', boca='A84A4A')
C(G, 'Enrique Ocho y Medio', 'T ce n bs pob co med za', gorra_plana, casaca(True, False), collar_oro, piel='F6D6BC', pelo='B5562A', torso='8A1F2E', raya='E8C98A', sombrero='221E24', media='F6F3EC', camisa='F6F3EC')
C(G, 'Barbanegrita', 'S ce n bs pan bt', barba_larga(1.22), 'Pelo_Melena', tricornio, casaca(False, False), piel=ME, pelo=NG, torso='4A2A2A', raya='F1EBDD', sombrero='26242A', cinta='D9A63E', piernas='2F3542', zapato='3A241A')
C(G, 'Nil Amstrónomo', 'S cr n bo co ca bt', espacial, guantes, piel=CL, pelo='B98545', torso='F1F1EE', torso2='B8BEC6', acento='C22F32', raya='2F5AA8', guante='B8BEC6', zapato='B8BEC6')
C(G, 'Isabel Segundona', 'P cr nc bo med za', labios, rizado(1.72, .050, False), 'Sombrero_Pamela', abrigo_largo, perlas, piel='F6D6BC', pelo='EDEAE2', torso='E58AB4', torso2='C8648E', sombrero='E58AB4', cinta='F6F3EC', boca='B8384A', zapato=NG, boton='F6F3EC')

G = 'Cine y tele'
C(G, 'Marilín Monrollo', 'P cr nc med za', labios, rizado(1.66, .056), falda(.58, .33, 'sin', True), aros, piel='F6D6BC', pelo='F0DC9A', torso='F6F3EC', torso2='E6E0D2', acento='E6E0D2', boca='C22F32', zapato='F6F3EC')
C(G, 'Odri Jambón', 'P cr nl sol med za ca mo co', labios, falda(.34, .22, 'sin'), perlas, piel='F6D6BC', pelo='2E201C', torso=NG, torso2=NG, acento=NG, gafa='221E24', boca='B8323E')
C(G, 'Alfred Jíchco', 'T cp n pap co pan za', morrazos, 'Torso_Traje', piel='F0CBAA', pelo='8E8880', torso='2A2A2E', torso2='3E3E44', acento='2F4A7D', piernas='2A2A2E', boca='C07068')
C(G, 'Arnol Chuarcenegro', 'sol ce nc bs ca co pan bt', tupe(.06), americana, piel=ME, pelo=CA, torso='221E24', torso2='3A3842', camisa='5A5A62', piernas='26242A', gafa=NG, zapato=NG)
C(G, 'Estif Yobs', 'T cr nl bs red co pit de', barba_corta, 'Torso_Jersey', piel=CL, pelo='8E8880', torso='26242A', torso2='2F2D34', acento='26242A', piernas='5B7596', zapato='B8BEC6', gafa=GR)
C(G, 'Pedro Almohadóvar', 'S cp n bs pan za', pelo_puas(3, .12, .075), americana, piel=CL, pelo='EDEAE2', torso='C22F32', torso2='8A1F26', camisa='4FC0C8', piernas='26242A')
C(G, 'Chiquito de la Cazuela', 'S cp n co pan za', sonrisa_grande, patillas, 'Torso_Camisa', piel=ME, pelo=GR, torso='F2A83A', torso2='C8453A', acento='2F8A6A', piernas='6A4E3B')
C(G, 'Penélope Cruces', 'P cr nl bo med za', melena_ondas, falda(.24, .27, 'sin', True), aros, piel=ME, pelo='3A221A', torso='A8203A', torso2='7A1428', acento='7A1428', boca='B02A38', zapato='7A1428')

assert len(LISTA) == 92, len(LISTA)
assert len(LISTA) == len({n for n, *_ in LISTA}), 'nombres repetidos'
print('CUANTOS', len(LISTA))

rig = base.load('Peaton'); scene = bpy.context.scene
def etiqueta(texto, x, y, tam=.092):
    cu = bpy.data.curves.new('t', 'FONT'); cu.body, cu.size, cu.align_x = texto, tam, 'CENTER'
    o = bpy.data.objects.new('t', cu); o.location, o.rotation_euler = (x, y - .55, -.30), (math.pi / 2, 0, 0)
    m = bpy.data.materials.get('Tinta') or bpy.data.materials.new('Tinta'); m.use_nodes = True
    next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (.01, .01, .015, 1)
    cu.materials.append(m); scene.collection.objects.link(o); return o
SOLO = [int(k) for k in os.environ.get('HOJAS', '').split(',') if k]
POR, FILA, GAP = 12, 6, 1.08
hojas = {}
for i, (name, parts, colors, _) in enumerate(LISTA):
    h, k = divmod(i, POR)
    if SOLO and h + 1 not in SOLO: continue
    pal = {**BASE, **colors}
    img = bpy.data.images.new(name, COLUMNAS, 1); px = []
    for c in range(COLUMNAS): v = pal[CLAVES[c]] if c < len(CLAVES) else 'FF00FF'; px += [int(v[j:j + 2], 16) / 255 for j in (0, 2, 4)] + [1.0]
    img.pixels = px; img.pack()
    mat = bpy.data.materials.new(name); mat.use_nodes = True; N, K = mat.node_tree.nodes, mat.node_tree.links
    sh = next(n for n in N if n.type == 'BSDF_PRINCIPLED'); sh.inputs['Roughness'].default_value = .9
    tx = N.new('ShaderNodeTexImage'); tx.image, tx.interpolation = img, 'Closest'; K.new(tx.outputs['Color'], sh.inputs['Base Color'])
    b = Builder()
    for p in parts:
        try: p(b, Q)
        except Exception as e: print('FALLO', name, getattr(p, '__name__', p), e); raise
    o = b.mesh('c%d' % i, rig); scene.frame_set(1 + (i * 7) % 30)
    g = bpy.context.evaluated_depsgraph_get(); hips = rig.matrix_world @ rig.pose.bones['mixamorig:Hips'].head
    m = bpy.data.meshes.new_from_object(o.evaluated_get(g)); m.materials.clear(); m.materials.append(mat); o.hide_render = True
    x, y = (k % FILA) * GAP, (k // FILA) * 100
    c = bpy.data.objects.new('M', m); c.matrix_world = Matrix.Translation((x - hips.x, y - hips.y, 0)) @ o.matrix_world; scene.collection.objects.link(c)
    hojas.setdefault(h, {}).setdefault(k // FILA, []).extend([c, etiqueta(f'{i + 9}. {name}', x, y, .092 if len(name) < 17 else .074)])
    print('TRI', i + 9, name, len(m.polygons))
world = bpy.data.worlds.new('W'); world.use_nodes = True; bg = world.node_tree.nodes['Background']; bg.inputs[0].default_value = (.62, .72, .86, 1); bg.inputs[1].default_value = .85; scene.world = world
sun = bpy.data.objects.new('Sol', bpy.data.lights.new('Sol', 'SUN')); sun.data.energy, sun.data.color, sun.rotation_euler = 3.0, (1, .93, .80), (.75, 0, -.45); scene.collection.objects.link(sun)
cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam); scene.camera = cam
E = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]; scene.render.engine = next((e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in E), 'CYCLES'); scene.view_settings.view_transform = 'Standard'
scene.render.resolution_x, scene.render.resolution_y = 1800, 800
todo = [o for f in hojas.values() for l in f.values() for o in l]
for h, filas in hojas.items():
    for f, objs in filas.items():
        n = len(objs) // 2; scene.render.resolution_x = 300 * n
        for o in todo: o.hide_render = o not in objs
        mid = (n - 1) * GAP / 2; y = f * 100
        cam.data.sensor_fit = 'HORIZONTAL'; cam.data.lens = 60 * 6 / n; cam.location = (mid + .2, y - 11.2, 1.55); cam.rotation_euler = (Vector((mid, y, .98)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = OUTDIR + f'h{h + 1:02d}_{f + 1}.png'; bpy.ops.render.render(write_still=True)
