"""Course-scoped academic planning and presentation of verified calculations."""
import re
import unicodedata
from dataclasses import dataclass
from decimal import Decimal, ROUND_HALF_UP


LABELS = {"ACD": "ACD", "APE": "APE", "AA": "Aprendizaje autónomo"}
PARTS = {1: "Primer parcial", 2: "Segundo parcial"}
STATUS = {"atraso": "entregas con plazo vencido", "descenso": "descenso entre evaluaciones",
          "finalizacion": "baja finalización registrada", "promedio": "promedio bajo",
          "pendientes": "actividades pendientes"}


def fold(text):
    return "".join(c for c in unicodedata.normalize("NFD", text.lower()) if not unicodedata.combining(c))


def score(value):
    if value is None:
        return "pendiente"
    return str(Decimal(str(value)).quantize(Decimal(".01"), rounding=ROUND_HALF_UP)).replace(".", ",")


def graded(value, maximum):
    return f"{score(value)} de {score(maximum)}" if value is not None and maximum is not None else "pendiente"


@dataclass(frozen=True)
class Intent:
    kind: str
    part: int | None = None
    component: str | None = None
    ids: tuple[int, ...] = ()
    person: str | None = None
    high: bool = False
    below: float | None = None
    activity: str | None = None

    def filters(self):
        view = {"calculation": "profile", "weakness": "profile", "compare_parts": "profile",
                "grades": "profile", "item": "profile"}.get(self.kind, self.kind)
        if self.kind == "report" and (self.ids or self.person):
            view = "profile"
        return {k: v for k, v in {"view": view, "part": self.part, "component": self.component,
                "students": ",".join(map(str, self.ids)) or None, "person": self.person,
                "descending": self.high if self.kind == "rank" else None, "below": self.below}.items() if v is not None}


def plan(request):
    question = request.question.strip()
    q = fold(question)
    history = next((h.academic for h in reversed(request.history)
                    if h.academic and h.academic.courseId == request.courseId), None)
    pinned = (request.studentId,) if request.studentId else ()
    parts = [i for i, pattern in [(1,r"\b(?:primer parcial|parcial (?:1|uno)|1p|p1)\b"),
                                  (2,r"\b(?:segundo parcial|parcial (?:2|dos)|2p|p2)\b")] if re.search(pattern,q)]
    part = parts[0] if len(parts)==1 else None
    both = len(parts)==2 or bool(re.search(r"ambos parciales|dos parciales|entre parciales|primer parcial.{0,24}\bsegundo\b",q))
    if both:
        part=None
    matches = [c for c,pattern in {"ACD":r"\bacd\b|contacto con el docente",
                                  "APE":r"\bape\b|practico experimental",
                                  "AA":r"\baa\b|aprendizaje autonomo"}.items() if re.search(pattern,q)]
    component = matches[0] if len(matches)==1 else None
    reference = bool(re.search(r"\b(?:su|sus|ellos|ellas|ese estudiante|esa estudiante|estos estudiantes|esos estudiantes|para el|para ella)\b",q))
    if history and len(history.studentIds)==1 and re.search(r"en que componente|presenta .*dificultad|cuanto obtuvo",q):
        reference=True
    implicit_reason=bool(re.fullmatch(r"[¿\s]*(?:y )?(?:por que|explica por que)[?\s.]*",q))
    if implicit_reason and history and history.studentIds:
        reference=True
    person = extract_name(question)
    named_activity=re.search(r"\b(?:nota|calificaci[oó]n)(?: exacta)? de (?:la actividad|la tarea|el examen)\s+(.+?)[?!.]*$",question,re.IGNORECASE)
    numbered_student=re.search(r"\bestudiante (?:id\s*[:#]?\s*|#)([1-9]\d{0,8})\b",q)
    if numbered_student:
        person=None
    follow_ids = tuple(history.studentIds[:12]) if history else ()
    ids = (int(numbered_student[1]),) if numbered_student else pinned or (follow_ids if reference and not person else ())

    if implicit_reason and history and ids:
        kind="support" if history.intent=="support" else "weakness" if history.intent=="weakness" else "calculation"
    elif re.search(r"\b(?:informe|reporte)\b|analisis (?:completo|integral)",q):
        kind = "report"
    elif re.search(r"recomend|interven[cg]|acciones pedagog",q):
        kind = "actions"
        if "cada estudiante" in q or "todos" in q:
            ids = pinned
    elif re.search(r"seguimiento|quienes necesitan|en riesgo",q) and (reference or re.search(r"estudiant|curso|quien|por que",q)):
        kind = "support"
        if not reference:
            ids = pinned
    elif re.search(r"componente",q) and re.search(r"dificult|mas bajo|mas debil|menor",q) and (ids or person):
        kind = "weakness"
    elif (both or (history and history.part and part and part!=history.part and reference)) and re.search(r"compar|diferencia|mejor|evolucion",q) and (ids or person):
        kind = "compare_parts"
        part = None
    elif re.search(r"\b(?:pendientes?|atrasadas?|vencidas?|progreso|finalizacion)\b",q) and re.search(r"actividades|entregas|estudiantes|curso|progreso",q):
        kind = "progress"
    elif re.search(r"nota final|nota definitiva",q) and re.search(r"sin |pendiente|no (?:tienen|han|cuentan)|falta",q) and not (ids or person):
        kind = "missing"
    elif re.search(r"compar|mejoraron|disminuyeron|descendieron|empeoraron",q) and re.search(r"estudiant|rendimiento|parcial",q) and not person:
        kind = "compare"
    elif re.search(r"actividad|\bape\b|examen",q) and re.search(r"resultados?|peores|mejores|dificultades",q) and not (ids or person):
        kind = "activities"
    elif named_activity and not (ids or person):
        kind = "activities"
    elif (re.search(r"promedio|rendimiento|calificacion|nota",q) or part or component) and re.search(r"mas bajo|mas alto|mejores|peores|inferior|clasifica|orden|ranking",q) and not (ids or person):
        kind = "rank"
    elif re.search(r"promedio|rendimiento",q) and re.search(r"curso|grupo|parcial|grupal",q) and not (ids or person) and not re.search(r"compar",q):
        kind = "overview"
    elif re.search(r"calcul|desglose|pondera|aporte",q) and (ids or person):
        kind = "calculation"
    elif re.search(r"\bexamen\s*[1-4]\b",q) and (ids or person):
        kind = "item"
    elif re.search(r"calific|notas?|rendimiento|acd|ape|component",q) and (ids or person) and not re.search(r"cuanto necesita|alcanzar",q):
        kind = "grades"
    elif ids and re.search(r"actividad|progreso|parcial",q) and not re.search(r"compar|alcanzar",q):
        kind = "grades"
    else:
        return None
    if part is None and not both and not re.search(r"nota final|definitiva",q) and reference and not person and history and kind in ("weakness","calculation","grades","support","progress"):
        part = history.part
    if component is None and not matches and reference and history and kind=="calculation":
        component=history.component
    threshold = re.search(r"(?:inferior(?:es)? a|por debajo de|menor(?:es)? a)\s+(\d{1,2}(?:[,.]\d{1,2})?)",q)
    below = float(threshold[1].replace(",",".")) if threshold else None
    return Intent(kind,part,component,ids,person,
                  bool(re.search(r"mas alto|mayor promedio|mejores|descendente",q)),
                  below if below is not None and 0<=below<=10 else None,
                  named_activity[1].strip(" «»\"'") if named_activity else None)


def extract_name(question):
    patterns = (
        r"(?:nota|calificaci[oó]n) del (?:primer|segundo) parcial de (.+?)(?=[?!.]|$)",
        r"(?:calificaci[oó]n|nota) (?:obtuvo|sac[oó]|tiene) (.+?)(?=\s+en\s+(?:el |la )?(?:examen|primer|segundo|parcial|actividad)|[?!.]|$)",
        r"(?:calificaci[oó]n|calificaciones|nota|notas|promedio|rendimiento) de (.+?)(?=\s+(?:del|en (?:el |la )?|por|entre)\s*(?:primer|segundo|parcial|examen|ambos|acd|ape|aa|actividad)|[?!.]|$)",
        r"(?:qu[eé] necesita|recomendaciones para|dificultades de|informe de|perfil de)\s+(.+?)(?=\s+(?:del|en)\s+(?:el |la )?(?:primer|segundo|parcial)|\s+(?:con tablas|con gr[aá]ficos|incluyendo)|[?!.]|$)",
    )
    for pattern in patterns:
        match=re.search(pattern,question,re.IGNORECASE)
        if match:
            name=match[1].strip(" ¿¡,")
            text=fold(name)
            if 1<len(name.split())<=6 and len(name)<=100 and not re.search(
                    r"^(?:la |el |los |las |un |una |cada |todos |este |esta |primer |segundo |moodle\b)|\
\b(?:curso|grupo|examen|parcial|clase|asignatura|matriculados)\b",text):
                return name
    return None


class Product:
    def __init__(self, data, intent, request, model):
        self.data, self.intent, self.request, self.model = data, intent, request, model
        self.notice=data.get("data",{})
        self.answer=""
        self.limitation=None
        self.facts=[]
        self.summary_ids=[]
        self.tables=[]
        self.charts=[]
        self.actions=[]
        self.inferences=[]
        self.focus=list(intent.ids)
        self.visual="individual" if intent.ids or intent.person else "course"

    def fact(self, label, value, highlight=False, url=None):
        identifier=f"E{len(self.facts)+1}"
        item={"id":identifier,"label":label,"value":value,"source":self.notice.get("source","UTAIA"),
              "updated":self.notice.get("synced")}
        if url:
            item["url"]=url
        self.facts.append(item)
        if highlight:
            self.summary_ids.append(identifier)
        return identifier

    def table(self, title, rows):
        if rows:
            self.tables.append({"title":title,"rows":rows})

    def chart(self, title, unit, rows, maximum=None, kind="bars", legend=None):
        if rows:
            card={"title":title,"unit":unit,"series":rows,"kind":kind,"legend":legend or unit}
            if maximum is not None:
                card["maximum"]=maximum
            self.charts.append(card)

    def part_label(self):
        return PARTS[self.intent.part] if self.intent.part else "Nota final" if self.data.get("structured") else "Promedio disponible"

    def group_rank(self):
        order=self.data.get("rank",[])
        valid=[r for r in order if r.get("score") is not None]
        label=self.intent.component or self.part_label()
        top=valid[:3]
        self.focus=[r["id"] for r in top]
        if top:
            description=", ".join(f"{r['name']} ({graded(r['score'],r['max'])})" for r in top)
            self.answer=f"En {label.lower()}, los resultados {'más altos' if self.intent.high else 'más bajos'} disponibles empiezan con {description}."
        else:
            self.answer=f"No hay calificaciones completas para ordenar por {label.lower()} con los filtros aplicados."
        if len(valid)<self.data.get("total",0) and self.intent.below is None:
            self.limitation="La tabla conserva a los matriculados con calificación pendiente. Solo las calificaciones disponibles reciben posición."
        rows=[]
        for row in order:
            record={"Estudiante":row["name"],"Posición":row.get("position"),label:row.get("score"),"Escala máxima":row.get("max"),
                    "Estado":"Calificación disponible" if row.get("score") is not None else "Pendiente"}
            rows.append(record)
            self.fact(row["name"],record, row in top)
        self.table("Clasificación de matriculados · "+label,rows)
        self.chart("Resultados por estudiante · "+label,"puntos",
                   [{"label":r["name"],"value":r["score"]} for r in valid[:12]],top[0]["max"] if top else None,legend=label)

    def individual(self):
        profiles=self.data.get("profiles",[])
        if not profiles:
            self.answer="Necesito identificar un estudiante matriculado en el curso activo."
            return
        self.focus=[p["id"] for p in profiles[:12]]
        self.visual="individual" if len(profiles)==1 else "students"
        target_exam=re.search(r"\bexamen\s*([1-4])\b",fold(self.request.question)) if self.intent.kind=="item" else None
        highlights=[]
        component_rows=[]
        for person in profiles:
            evaluation=person.get("score") or {}
            all_parts=evaluation.get("parts",[])
            parts=[p for p in all_parts if self.intent.part is None or p["number"]==self.intent.part]
            complete=[p for p in parts if p.get("score") is not None]
            name=person["name"]
            summary=person.get("summary",{})
            relevant=[]
            for partial in parts:
                plabel=PARTS[partial["number"]]
                self.fact(f"{name} · {plabel}",{"Estudiante":name,"Parcial":plabel,"Nota":partial.get("score"),
                          "Escala máxima":partial.get("max"),"Subtotal":partial.get("subtotal")},
                          self.intent.kind in ("calculation","compare_parts"))
                for comp in partial.get("components",[]):
                    if self.intent.component and comp["code"]!=self.intent.component:
                        continue
                    row={"Estudiante":name,"Parcial":plabel,"Componente":comp["code"],"Aporte":comp.get("score"),
                         "Aporte máximo":comp.get("max"),"Calificadas":comp.get("graded"),"Esperadas":comp.get("expected")}
                    component_rows.append(row)
                    self.fact(f"{name} · {comp['code']} · {plabel}",row,self.intent.kind=="calculation")
                    for item in comp.get("items",[]):
                        if target_exam and fold(item["name"]).strip()!=f"examen {target_exam[1]}":
                            continue
                        activity={"Actividad":item["name"],"Parcial":plabel,"Componente":comp["code"],"Nota":item.get("grade"),
                                  "Máximo":item.get("max"),"Peso en el componente (%)":item.get("weightPercent"),
                                  "Aporte al parcial":item.get("points"),"Aporte máximo":item.get("contribution"),
                                  "Peso en la nota final (%)":item.get("finalWeightPercent"),
                                  "Aporte a la nota final":item.get("finalPoints"),"Estado":item["state"]}
                        relevant.append(activity)
                        self.fact(f"{name} · {item['name']}",activity,self.intent.kind=="item",item.get("moodleLink"))
            if not all_parts and not target_exam:
                for row in person.get("trend") or []:
                    relevant.append({"Actividad":row["name"],"Nota":row.get("grade"),"Máximo":row.get("max"),
                                     "Estado":row.get("state")})
                if relevant:
                    self.limitation="El curso tiene notas por actividad y carece de una estructura de parciales disponible en Moodle."
            if relevant:
                self.table(f"Calificaciones por actividad · {name}",relevant)
            if self.intent.kind=="weakness":
                weak=person.get("weakest")
                if weak:
                    label=LABELS.get(weak["code"],weak["code"])
                    scope=PARTS[weak["part"]].lower()
                    if weak["compared"]<2:
                        highlights.append(f"{name} solo tiene un componente completo en el alcance consultado: {label} ({graded(weak['score'],weak['max'])}).")
                    elif weak["tied"]>1:
                        highlights.append(f"El menor resultado relativo de {name} está empatado. {label} obtuvo {graded(weak['score'],weak['max'])} en el {scope}.")
                    else:
                        highlights.append(f"En el {scope}, el componente con menor rendimiento de {name} fue {label}: {graded(weak['score'],weak['max'])} ({score(weak['percentage'])} %).")
                    self.fact(f"{name} · menor rendimiento relativo",{"Componente":label,"Parcial":PARTS[weak["part"]],
                              "Aporte":weak["score"],"Escala máxima":weak["max"],"Porcentaje":weak["percentage"]},True)
                else:
                    highlights.append(f"Faltan aportes completos para identificar un componente con menor rendimiento de {name}.")
            elif self.intent.kind=="item":
                if relevant:
                    item=relevant[0]
                    highlights.append(f"{name} obtuvo {graded(item['Nota'],item['Máximo'])} en {item['Actividad']}." if item['Nota'] is not None else
                                      f"En {item['Actividad']}, {name} figura con el estado «{item['Estado'].lower()}».")
                else:
                    highlights.append(f"No encontré el examen solicitado en el alcance consultado para {name}.")
            elif self.intent.kind=="calculation":
                if self.intent.part is None and re.search(r"nota final|definitiva",fold(self.request.question)):
                    if evaluation.get("final") is not None and len(complete)==2:
                        highlights.append(f"La nota final de {name} es {graded(evaluation['final'],10)}. Es el promedio de {graded(complete[0]['score'],10)} y {graded(complete[1]['score'],10)}.")
                        self.fact(f"{name} · nota final",{"Nota final":evaluation["final"],"Escala máxima":10},True)
                    else:
                        highlights.append(f"La nota final de {name} queda pendiente hasta completar los dos parciales.")
                for partial in parts:
                    components=partial.get("components") or []
                    terms=[f"{cc['code']} ({graded(cc['score'],cc['max'])})" for cc in components]
                    label=PARTS[partial["number"]].lower()
                    if self.intent.component:
                        chosen=next((cc for cc in components if cc["code"]==self.intent.component),None)
                        if chosen:
                            points=chosen.get("score")
                            highlights.append(f"En {label}, {name} tiene {graded(points,chosen['max'])} en {chosen['code']}. Los aportes de cada actividad figuran en la tabla.")
                    elif partial.get("score") is not None:
                        highlights.append(f"{name} obtuvo {graded(partial['score'],partial['max'])} en el {label}. Se suman los aportes de {', '.join(terms)}.")
                    else:
                        highlights.append(f"El {label} de {name} está pendiente. El subtotal registrado es {score(partial.get('subtotal'))}. La tabla identifica las notas faltantes.")
                items=[i for p in parts for c in p.get("components",[]) if not self.intent.component or c["code"]==self.intent.component
                       for i in c.get("items",[])]
                rule=("Aporte al parcial = (nota Moodle / 10) × aporte máximo." if items and
                      all(i.get("min")==0 and i.get("max")==10 for i in items) else
                      "El aporte usa la escala original de Moodle y el peso de la actividad en su componente.")
                self.limitation=f"{rule} La nota final promedia los dos parciales completos."
            elif self.intent.kind=="compare_parts":
                if len(complete)==2:
                    delta=evaluation.get("change")
                    change=("se mantuvo igual" if delta==0 else
                            f"{'subió' if delta>0 else 'bajó'} {score(abs(delta))} puntos") if delta is not None else "se comparó en la tabla"
                    highlights.append(f"{name} pasó de {graded(parts[0]['score'],parts[0]['max'])} en el primer parcial a {graded(parts[1]['score'],parts[1]['max'])} en el segundo. Su nota {change}.")
                    self.fact(f"{name} · diferencia entre parciales",{"Cambio en puntos":delta,"Nota final":evaluation.get("final")},True)
                else:
                    known=", ".join(f"{PARTS[p['number']].lower()} ({graded(p['score'],p['max'])})" for p in complete)
                    highlights.append(f"{name} tiene disponible {known}. Falta un parcial para medir el cambio." if known else
                                      f"Ambos parciales de {name} siguen pendientes.")
            else:
                totals=", ".join(f"{PARTS[p['number']].lower()} ({graded(p['score'],p['max'])})" for p in complete)
                highlights.append(f"{name} tiene {totals}. El desglose muestra la nota original y su aporte." if totals else
                                  f"Las calificaciones disponibles de {name} se detallan por actividad. La tabla indica los estados pendientes.")
            if len(profiles)==1 and complete and self.intent.kind!="item":
                self.chart(f"Parciales de {name}","puntos", [{"label":PARTS[p["number"]],"value":p["score"]} for p in complete],10,legend="Nota individual")
            if self.intent.kind=="report":
                self.fact(f"{name} · seguimiento",{"Progreso (%)":summary.get("progress"),"Pendientes":summary.get("pending"),
                          "Atrasadas":summary.get("late"),"Alertas vigentes":len(person.get("alerts",[]))},True)
        self.answer=" ".join(highlights)
        if component_rows and self.intent.kind!="item":
            self.tables.insert(0,{"title":"Aportes por parcial y componente","rows":component_rows})

    def activities(self):
        rows_act=[r for r in self.data.get("activities",[]) if r.get("average") is not None]
        if self.intent.activity:
            target=fold(self.intent.activity)
            rows_act=[r for r in rows_act if target in fold(r["name"])]
        if self.intent.high:
            rows_act.reverse()
        top=rows_act[:3]
        relation="más altos" if self.intent.high else "más bajos"
        if self.intent.activity:
            if len(top)==1:
                item=top[0]
                self.answer=f"«{item['name']}» tiene un promedio grupal de {graded(item['average'],10)}. Indica un estudiante para consultar su calificación individual."
            elif not top:
                self.answer="No encontré una actividad calificada con ese nombre en el curso activo."
                self.limitation="La búsqueda se limita a las actividades autorizadas de este curso."
            else:
                self.answer="Hay varias actividades con un nombre parecido. Indica cuál necesitas y, para una nota individual, el nombre del estudiante."
        elif top:
            labels=", ".join(f"{r['name']} ({graded(r['average'],10)})" for r in top)
            self.answer=f"Los promedios grupales {relation} entre las actividades con notas son {labels}."
        else:
            self.answer="Con el filtro elegido todavía no hay actividades con una calificación numérica disponible."
        rows=[]
        for item in rows_act:
            row={"Actividad":item["name"],"Parcial":PARTS.get(item["part"]),"Componente":item["component"],
                 "Promedio grupal":item["average"],"Escala máxima":10,"Notas disponibles":item["gradeCount"]}
            rows.append(row)
            self.fact(item["name"],row,item in top)
        self.table("Promedios grupales por actividad",rows)
        self.chart("Promedios de actividades · curso","puntos",
                   [{"label":i["name"],"value":i["average"]} for i in rows_act[:12]],10,legend="Promedio grupal")

    def support(self):
        subjects=self.data.get("profiles",[])
        selected=[]
        for subject in subjects:
            summary=subject["summary"]
            if subject["alerts"] or summary["late"]>0:
                selected.append(subject)
        selected.sort(key=lambda s:s.get("supportRank",0))
        most=bool(re.search(r"cual de ell[oa]s|quien de ell[oa]s|quien necesita mayor",fold(self.request.question)))
        if most and selected:
            selected=selected[:1]
        self.focus=[s["id"] for s in selected[:12]]
        self.visual="individual" if len(self.focus)==1 and most else self.visual
        self.answer=("Las señales vigentes o entregas vencidas indican seguimiento para "+", ".join(s["name"] for s in selected[:4])+"."
                     if selected else "No encontré alertas vigentes ni entregas vencidas confirmadas en el alcance consultado.")
        rows=[]
        for subject in selected:
            name=subject["name"]
            for alert in subject["alerts"]:
                row={"Estudiante":name,"Motivo":alert["rule"],"Actividad":alert["activity"],
                     "Indicador":alert["indicator"],"Valor":alert["observed"],"Unidad":alert["unit"],
                     "Umbral":alert["threshold"],"Fecha":alert.get("evidenceDate")}
                rows.append(row)
                self.fact(f"{name} · {alert['rule']}",row,len(rows)<=4)
            if subject["summary"]["late"]>0 and not subject["alerts"]:
                row={"Estudiante":name,"Motivo":"Entregas vencidas confirmadas","Valor":subject["summary"]["late"],"Unidad":"actividades"}
                rows.append(row)
                self.fact(f"{name} · entregas vencidas",row,len(rows)<=4)
        self.table("Seguimiento con evidencias",rows)

    def compare_group(self):
        rows=[]
        up=[]
        down=[]
        for person in self.data.get("profiles",[]):
            s=person["summary"]
            change=s.get("change")
            state="Pendiente" if change is None else "Mejoró" if change>0 else "Disminuyó" if change<0 else "Sin cambio"
            row={"Estudiante":person["name"],"Primer parcial / 10":s.get("first"),"Segundo parcial / 10":s.get("second"),
                 "Cambio en puntos":change,"Resultado":state,"Nota final / 10":s.get("final")}
            if state=="Mejoró": up.append(person["name"])
            if state=="Disminuyó": down.append(person["name"])
            rows.append(row)
            self.fact(person["name"],row,len(rows)<=4)
        self.answer=(f"Mejoraron {', '.join(up)}. " if up else "No hay mejoras confirmadas. ")+(f"Disminuyeron {', '.join(down)}. " if down else "No hay descensos confirmados. ")+"La tabla compara a los matriculados y señala los parciales pendientes."
        self.table("Comparación de parciales por estudiante",rows)
        self.chart("Parciales por estudiante","puntos",[{"label":r["Estudiante"],"value":r["Primer parcial / 10"],
                   "comparison":r["Segundo parcial / 10"]} for r in rows[:12]
                   if r["Primer parcial / 10"] is not None or r["Segundo parcial / 10"] is not None],10,
                   kind="grouped",legend="Primer parcial")

    def pending(self):
        rows=[]
        missing=self.intent.kind=="missing"
        late=bool(re.search(r"atrasadas?|vencidas?",fold(self.request.question)))
        show_all=not missing and not re.search(r"pendientes?|atrasadas?|vencidas?",fold(self.request.question))
        for person in self.data.get("profiles",[]):
            s=person["summary"]
            if missing and s.get("final") is not None:
                continue
            if not (missing or show_all) and not s["late" if late else "pending"]:
                continue
            row={"Estudiante":person["name"],"Primer parcial / 10":s.get("first"),"Segundo parcial / 10":s.get("second")}
            if not missing:
                row={"Estudiante":person["name"],"Actividades pendientes":s["pending"],"Atrasadas":s["late"],"Progreso (%)":s.get("progress"),
                     "Actividades identificadas":", ".join(a["name"] for a in person.get("pendingItems",[]) if not late or a["late"]) or None}
            rows.append(row)
            self.fact(person["name"],row,len(rows)<=4)
        target="sin nota final disponible" if missing else "con actividades atrasadas" if late else "con actividades pendientes"
        if missing and not self.data.get("structured"):
            self.answer="El curso no tiene un cálculo de nota final por parciales disponible. Puedo consultar las notas por actividad o el promedio disponible."
            return
        self.answer=(f"Encontré {len(rows)} estudiantes {target}: {', '.join(r['Estudiante'] for r in rows[:4])}."
                     if rows else f"No encontré estudiantes {target} en el alcance consultado.")
        if show_all:
            self.answer="La tabla muestra el progreso registrado y las entregas pendientes de los estudiantes consultados."
            self.chart("Progreso registrado por estudiante","%",[{"label":r["Estudiante"],"value":r["Progreso (%)"]} for r in rows[:12]
                       if r["Progreso (%)"] is not None],100,legend="Actividades completadas")
        self.table("Notas finales pendientes" if missing else "Actividades y avance",rows)

    def report(self):
        if self.intent.ids or self.intent.person:
            self.individual()
            return
        metrics=self.data.get("metrics") or {}
        averages=self.data.get("averages") or {}
        self.answer=f"El informe de {self.data['course']['name']} cubre {self.data['total']} estudiantes matriculados y las evidencias disponibles de evaluación, progreso y alertas."
        indicators={"Primer parcial":averages.get("first"),"Segundo parcial":averages.get("second"),"Nota final":averages.get("final"),
                    "Progreso (%)":metrics.get("progress"),"Alertas vigentes":metrics.get("activeAlerts")}
        self.fact("Indicadores del curso",indicators,True)
        rows=[]
        for person in self.data.get("profiles",[]):
            info=person["summary"]
            rows.append({"Estudiante":person["name"],"Primer parcial":info.get("first"),"Segundo parcial":info.get("second"),
                         "Nota final":info.get("final"),"Progreso (%)":info.get("progress"),"Alertas":len(person["alerts"])})
        self.table("Resumen académico por estudiante",rows)
        self.chart("Promedios del curso por parcial","puntos",[{"label":label,"value":value}
                   for label,value in list(indicators.items())[:3] if value is not None],10,legend="Promedio grupal")
        self.chart("Distribución de notas finales","estudiantes",[{"label":b["range"],"value":b["count"]}
                   for b in metrics.get("distribution",[])],legend="Estudiantes")
        saved=self.answer
        self.activities()
        self.support()
        self.answer=saved
        self.focus=[]

    def overview(self):
        averages=self.data.get("averages") or {}
        metrics=self.data.get("metrics") or {}
        key={1:"first",2:"second"}.get(self.intent.part,"final")
        result=averages.get(key) if self.data.get("structured") else metrics.get("average")
        label=self.part_label()
        if result is not None:
            self.answer=f"El promedio grupal de {label.lower()} es {graded(result,10)}."
        else:
            self.answer=f"El grupo aún no tiene calificaciones completas para promediar {label.lower()}."
        if self.data.get("structured"):
            self.fact(label,{"Promedio grupal / 10":result},True)
        else:
            self.fact("Promedio UTAIA / 10",result,True)
        trend=[{"label":x["activity"],"value":x["value"]} for x in metrics.get("trend",[]) if x.get("value") is not None]
        if self.intent.part is None:
            self.chart("Evolución del curso","puntos",trend[-10:],10,kind="line",legend="Promedio grupal")

    def recommendation_inputs(self):
        subjects=self.data.get("profiles",[])
        self.focus=[p["id"] for p in subjects[:12]]
        self.answer=(f"Preparé propuestas para {len(subjects)} estudiantes a partir de sus calificaciones, entregas y alertas vigentes."
                     if subjects else "No encontré estudiantes para los filtros elegidos.")
        entries=[]
        for subject in subjects:
            name=subject["name"]
            attention=subject.get("attention") or []
            summary=subject["summary"]
            items=[]
            for item in attention[:3]:
                state=item["state"]
                objective={"Sin entrega":"entrega","Pendiente de calificar":"retroalimentacion"}.get(state,"practica")
                base={"Actividad":item["name"],"Componente":item["code"],"Parcial":PARTS[item["part"]],
                      "Nota":item["grade"],"Escala máxima":item["max"],"Estado":state}
                source=self.fact(f"{name} · {item['name']}",base)
                items.append({"id":source,"focus":item["name"],"component":item["code"],"action":objective})
            if subject["alerts"]:
                alert=subject["alerts"][0]
                base={"Actividad":alert["activity"],"Indicador":alert["indicator"],"Valor":alert["observed"],
                      "Unidad":alert["unit"],"Umbral":alert["threshold"],"Progreso (%)":summary.get("progress")}
                source=self.fact(f"{name} · {alert['rule']}",base)
                if not items:
                    items.append({"id":source,"focus":alert["activity"],"component":None,
                                  "action":"entrega" if alert["kind"]=="atraso" else "seguimiento"})
            if not items:
                proof=self.fact(f"{name} · cobertura",{"Progreso (%)":summary.get("progress"),"Pendientes":summary.get("pending")})
                items.append({"id":proof,"focus":None,"component":None,"action":"comprobar"})
            entries.append({"id":subject["id"],"name":name,"options":items})
        return entries

    def recommendations(self, entries, choices):
        rows=[]
        for entry in entries:
            selected=next((option for option in entry["options"] if option["id"]==choices.get(entry["id"])),entry["options"][0])
            focus=selected["focus"]
            action=selected["action"]
            if action=="entrega":
                text=f"Revisa con {entry['name']} la consigna de «{focus}», acuerda una fecha de entrega y verifica la evidencia recibida."
            elif action=="retroalimentacion":
                text=f"Completa la calificación de «{focus}» de {entry['name']} y comparte una observación concreta según la rúbrica."
            elif action=="practica":
                text=f"Revisa con {entry['name']} un criterio de la rúbrica de «{focus}». Usa un ejemplo resuelto y verifica el avance con una práctica breve."
            elif action=="seguimiento":
                text=f"En tutoría con {entry['name']}, revisa la evidencia de «{focus}» y acuerda un producto breve para comprobar el avance."
            else:
                text=f"Confirma con {entry['name']} qué actividades ya tienen evidencia antes de decidir una intervención."
            rows.append({"Estudiante":entry["name"],"Actividad":focus,"Acción sugerida":text,"Evidencia":selected["id"]})
            self.actions.append({"text":text,"evidence":[selected["id"]]})
            if len(self.inferences)<3:
                proof=next((f for f in self.facts if f["id"]==selected["id"]),None)
                if proof:
                    self.summary_ids.append(proof["id"])
                    if action=="entrega":
                        note=f"La falta de entrega registrada en «{focus}» ofrece un punto concreto para dar seguimiento a {entry['name']}."
                    elif action=="retroalimentacion":
                        note=f"La actividad «{focus}» de {entry['name']} requiere retroalimentación antes de interpretar su desempeño."
                    elif action=="practica":
                        note=f"La calificación de «{focus}» permite enfocar un refuerzo específico para {entry['name']}."
                    else:
                        note=f"Conviene revisar la cobertura disponible de {entry['name']} antes de decidir el tipo de apoyo."
                    self.inferences.append({"text":note,"evidence":[proof["id"]]})
        self.table("Recomendaciones por estudiante",rows)

    def response(self, traces):
        return {"answer":self.answer,"facts":[f for f in self.facts if f["id"] in self.summary_ids][:8],
                "inferences":self.inferences,"recommendations":self.actions,"uncertainty":self.limitation,
                "evidence":self.facts,"tools":traces,"sources":[{"source":self.notice.get("source","UTAIA"),
                "updated":self.notice.get("synced"),"partial":self.notice.get("partial",False)}],
                "tables":self.tables,"charts":self.charts,"model":self.model,"courseId":self.request.courseId,
                "studentId":self.focus[0] if len(self.focus)==1 else self.request.studentId,
                "academic":{"courseId":self.request.courseId,"studentIds":self.focus,"part":self.intent.part,
                            "component":self.intent.component,"intent":self.intent.kind,"scope":self.visual}}
