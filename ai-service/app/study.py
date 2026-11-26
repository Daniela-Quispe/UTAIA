"""Plan sections derived from authorized facts and constrained model selections."""
import json
import re
from dataclasses import dataclass

from .academic import PARTS, fold, score


WORDS = {"un": 1, "uno": 1, "dos": 2, "tres": 3, "cuatro": 4, "cinco": 5, "siete": 7, "catorce": 14,
         "diez": 10, "quince": 15, "veinte": 20, "treinta": 30, "cuarenta y cinco": 45, "sesenta": 60}
NUM = r"(\d{1,3}|" + "|".join(sorted(WORDS, key=len, reverse=True)) + ")"


def number(value):
    return int(value) if value.isdigit() else WORDS[value]


@dataclass(frozen=True)
class StudyIntent:
    options: dict
    ids: tuple = ()
    name: str | None = None
    lowest: int | None = None
    revision: bool = False

    def filters(self):
        return {key: value for key, value in {
            "students": ",".join(map(str, self.ids)) or None,
            "person": self.name, "lowest": self.lowest, "component": self.options.get("component")
        }.items() if value is not None}


def intent(req):
    if req.study:
        return StudyIntent(req.study.model_dump(), (req.studentId,) if req.studentId else ())
    q = fold(req.question)
    plan = re.search(r"\bplan\b.{0,25}\b(?:estudio|personalizado|anterior)\b", q)
    revision = bool(re.search(r"(?:modific|ajust|cambia|adapta|reduc|amplia|revisa).{0,35}\bplan\b", q))
    analysis = re.search(r"temas.{0,32}reforz|(?:actividades|ejercicios).{0,45}mejorar|recomendaciones personalizadas", q)
    previous = next((x.academic for x in reversed(req.history)
                     if x.academic and x.academic.courseId == req.courseId and
                     (x.academic.studyDays if revision else x.academic.studentIds)), None)
    if not (plan or analysis or revision):
        return None
    days = re.search(NUM+r"\s*dias?\b", q)
    minutes = re.search(NUM+r"\s*minutos?\b",q)
    component = next((c for c in ("ACD","APE","AA") if re.search(r"\b"+c.lower()+r"\b",q)),None)
    component = component or (previous.component if revision and previous else None)
    group = re.search(NUM+r"\s+estudiantes?\s+con\s+(?:el\s+)?(?:menor|mas bajo|mas bajos|peor)",q)
    name = None
    if not group:
        for pattern in (
            r"\bpara\s+([\wÀ-ÿ]+(?:[ -][\wÀ-ÿ]+){1,5})(?=\s+(?:durante|con|en|por|de\s+\w+\s+d[ií]as)\b|[?!.;,]|$)",
            r"(?:reforzar|mejorar)\s+([\wÀ-ÿ]+(?:[ -][\wÀ-ÿ]+){1,5})(?=\s+(?:en|durante)\b|[?!.;,]|$)",
        ):
            found = re.search(pattern,req.question,re.IGNORECASE)
            if found and not re.match(r"(?:el|la|los|las|su|un|una|que|cada|todo|todos|todas|mejorar|reforzar|estudiar)\b",fold(found[1])):
                name = found[1].strip()
                break
    if analysis and not (plan or revision or name or req.studentId or (previous and previous.studentIds)):
        return None
    ids = (req.studentId,) if req.studentId else ()
    if not (ids or name or group) and previous and (revision or re.search(r"\b(?:su|sus|ese|esa|anterior)\b",q)):
        ids = tuple(previous.studentIds[:5])
    directives=re.split(r"\b(?:instrucciones adicionales|indicaciones adicionales)\s*[:.]\s*",req.question,flags=re.IGNORECASE)
    options = {"kind": "plan" if plan or revision else "analysis",
               "days": number(days[1]) if days else previous.studyDays if revision and previous else 7,
               "minutes": number(minutes[1]) if minutes else (previous.studyMinutes or 30) if revision and previous else 30,
               "instructions": directives[-1][:600] if len(directives)>1 else req.question[:600] if revision else "",
               "component":component}
    return StudyIntent(options,ids,name,number(group[1]) if group and not req.studentId else None,revision)


def topic(evidence):
    title = re.sub(r"^(?:ACD|APE|AA)\s*\d*\s*[·:-]\s*", "", evidence["activity"]).strip()
    if re.fullmatch(r"(?:examen|evaluacion|tarea|actividad|cuestionario|prueba)(?:\s*\d+)?", fold(title)):
        description= evidence.get("description") or ""
        explicit=re.search(r"\b(?:tema|contenido|unidad)\s*[:–-]\s*([^.!?;\n]{5,140})",description,re.IGNORECASE)
        return explicit[1].strip() if explicit else None
    return title if evidence["id"].startswith("A") else None


METHODS = {
    "worked": ("Resuelve un ejemplo de la consigna y explica cada decisión.", "Compara la solución con la rúbrica o la corrección docente."),
    "practice": ("Rehaz una parte de la actividad sin apuntes y corrige los pasos que causaron dificultad.", "Entrega el intento y su corrección."),
    "explain": ("Prepara una explicación breve del procedimiento y aplícalo a un ejemplo de la actividad.", "Presenta la explicación y justifica dos decisiones."),
    "submission": ("Prepara un avance de recuperación y señala los requisitos que ya cubre.", "Revisa el avance con el docente y confirma la entrega."),
    "feedback": ("Contrasta la entrega con la rúbrica y prepara dos preguntas concretas para la devolución docente.", "Registra la devolución y una corrección aplicable."),
    "coverage": ("Reúne las evidencias y verifica con el docente qué actividades siguen pendientes.", "Acordar el primer ejercicio tras confirmar los registros."),
}


def eligible(e):
    if e["status"] == "Sin entrega":
        return ["submission", "worked"]
    if e["status"] == "Pendiente de calificar":
        return ["feedback", "explain"]
    if e["id"].startswith("A"):
        return ["worked", "practice", "explain"]
    return ["coverage"]


def selection(profiles, choices):
    """Discard any proposed activity, method or student outside the read-only evidence."""
    by_student = {p["id"]: {e["id"]: eligible(e) for e in p["focus"] or [p["reference"]]} for p in profiles}
    accepted = {}
    for entry in choices if isinstance(choices,list) else []:
        if not isinstance(entry,dict):
            continue
        student, ref, method = entry.get("student"), entry.get("evidence"), entry.get("method")
        if type(student) is int and isinstance(ref,str) and isinstance(method,str) and method in by_student.get(student,{}).get(ref,[]):
            accepted.setdefault(student,(ref,method))
    return accepted


def model_input(profiles, options):
    return json.dumps({"instructions":options["instructions"],"days":options["days"],"minutes":options["minutes"],
        "profiles":[{"student":p["id"],"focus":[{"id":e["id"],"activity":e["activity"],"state":e["status"],
            "grade":e["normalized"],"description":(e.get("description") or "")[:190],"allowed":eligible(e)}
            for e in p["focus"] or [p["reference"]]]} for p in profiles]},ensure_ascii=False)


def describe(e):
    label = e["activity"]
    if e.get("grade") is not None and e.get("max") is not None:
        label += f" · {score(e['grade'])} de {score(e['max'])}"
    else:
        label += f" · {e['observation'].lower()}"
    if e.get("component") and e.get("part"):
        label += f" · {e['component']}, {PARTS[e['part']].lower()}"
    return label


def document(profile, options, source, choice):
    focus = list(profile["focus"] or [profile["reference"]])
    if choice:
        focus.sort(key=lambda e:e["id"]!=choice[0])
    resources=profile.get("resources",[])
    evidence = list({e["id"]:e for e in focus+profile["strengths"]+profile["alerts"]+resources+[profile["reference"]]}.values())
    summary = profile["summary"]
    details = [describe(e) for e in focus if e["id"].startswith("A")]
    name = profile["name"]
    diagnosis = (f"En {name}, la prioridad de refuerzo es {details[0]}." if details else
                 f"Las notas disponibles de {name} están en el umbral del curso o por encima de él dentro de esta consulta. Conviene comprobar la cobertura y consolidar lo ya evaluado."
                 if profile.get("hasGrades") else
                 f"Los registros disponibles de {name} requieren confirmar la cobertura antes de localizar una dificultad.")
    if profile["alerts"]:
        diagnosis += f" Hay alertas vigentes vinculadas al seguimiento de {name}."
    if summary.get("progress") is not None:
        diagnosis += f" Progreso registrado: {score(summary['progress'])} %."
    themes = list(dict.fromkeys(t for e in focus if (t:=topic(e))))
    gaps = [e["activity"] for e in focus if e["id"].startswith("A") and not topic(e)]
    limitation = ("Moodle no detalla el tema de " + ", ".join(gaps) + ". Los ejercicios se apoyan en la consigna y en la revisión docente."
                  if gaps else "Las evidencias recuperadas no identifican un tema que requiera refuerzo." if not themes and not details else None)
    recommendations = []
    for e in focus[:3]:
        method = choice[1] if choice and e["id"]==choice[0] else eligible(e)[0]
        exercise, indicator = METHODS[method]
        area = topic(e)
        target = f"Practicar «{area or e['activity']}» con la evidencia disponible." if e["id"].startswith("A") else "Comprobar la cobertura del registro académico."
        recommendations.append({"activity":e["activity"],"action":target,"exercise":exercise,
            "objective":f"Identificar y corregir un error verificable en «{e['activity']}»." if method not in ("submission","feedback","coverage") else target,
            "indicator":indicator,"evidence":[e["id"]]})
    schedule = []
    if options["kind"]=="plan":
        stages = ["Explorar la consigna y anotar las dudas.", "Practicar con un ejemplo de la actividad.",
                  "Comprobar el resultado y explicar una corrección.", "Aplicar la corrección a un intento nuevo."]
        for index in range(options["days"]):
            recommendation = recommendations[index % len(recommendations)]
            stage = stages[index//len(recommendations) % len(stages)]
            final = index==options["days"]-1
            schedule.append({"day":index+1,"minutes":options["minutes"],"objective":recommendation["objective"],
                "activity":f"{recommendation['activity']} · {stage} {recommendation['exercise']}",
                "check":recommendation["indicator"]+(" Comparte el avance para la revisión docente." if final else ""),
                "evidence":recommendation["evidence"]})
    return {"studentId":profile["id"],"options":options,"text":{"diagnosis":diagnosis,
        "strengths":[describe(e) for e in profile["strengths"]],"difficulties":details+[describe(e) for e in profile["alerts"]],
        "topics":themes,"objectives":["Mejorar el desempeño en las actividades prioritarias mediante práctica y retroalimentación.",
                                     *[r["objective"] for r in recommendations]],
        "strategies":[*[r["exercise"] for r in recommendations],
                      *[f"Consulta «{r['activity']}» en Moodle y comprueba si aporta un ejemplo aplicable a la consigna." for r in resources]],
        "outcomes":[f"Presentar una evidencia de avance para «{r['activity']}»." for r in recommendations],
        "followUp":[r["indicator"] for r in recommendations],"recommendations":recommendations,
        "schedule":schedule,"limitation":limitation},"evidence":evidence,"source":source,"modelApplied":bool(choice)}
