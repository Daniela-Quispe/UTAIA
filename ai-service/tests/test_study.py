import asyncio
import json

import pytest

from app.main import AcademicContext, Recent, Request
from app.study import document, intent, topic, validate
from app import main, study
from fastapi import HTTPException


def test_natural_plan_group_and_revision():
    plan = intent(Request(courseId=2, question="Genera un plan de estudio de siete días para Ana Luna."))
    assert plan.name == "Ana Luna"
    assert plan.options["days"] == 7
    lowest = intent(Request(courseId=2, question="Genera un plan personalizado para los tres estudiantes con menor promedio."))
    assert lowest.lowest == 3 and lowest.name is None
    history = Recent(question="Mi plan", answer="Plan", academic=AcademicContext(
        courseId=2, studentIds=[5], intent="study_plan", scope="individual", studyDays=5, studyMinutes=45))
    updated = intent(Request(courseId=2, question="Modifica el plan anterior para que el estudiante estudie treinta minutos diarios.", history=[history]))
    assert updated.ids == (5,) and updated.revision
    assert updated.options["days"] == 5 and updated.options["minutes"] == 30
    ape = intent(Request(courseId=2, question="¿Qué actividades debería realizar para mejorar su rendimiento en APE?", history=[history]))
    assert ape.ids == (5,) and not ape.name and ape.options["component"] == "APE"
    long=intent(Request(courseId=2, question="Crea un plan de estudio para Ana Luna durante cuatro semanas con 25 minutos diarios."))
    assert long.options["days"]==28 and long.options["minutes"]==25 and long.name=="Ana Luna"
    assert intent(Request(courseId=2, question="Genera recomendaciones pedagógicas grupales.")).filters()=={"group":"true"}
    assert intent(Request(courseId=2, question="Dame recomendaciones pedagógicas para Ana Luna.")).name=="Ana Luna"
    follow=intent(Request(courseId=2, question="¿Y las recomendaciones?",history=[history]))
    assert follow.ids==(5,) and follow.options["kind"]=="analysis"


def evidence(ref, activity, description=None):
    return {"id":ref,"activity":activity,"observation":"Calificación registrada","status":"Calificada",
            "component":"APE","part":1,"grade":2,"max":10,"normalized":2,"date":None,"url":None,"description":description}


def profile(identifier, activity):
    anchor = evidence(f"A{identifier}", activity)
    return {"id":identifier,"name":f"Estudiante {identifier}","focus":[anchor],"strengths":[],"alerts":[],
            "reference":dict(anchor,id=f"S{identifier}",normalized=None,grade=None),"summary":{"progress":50},
            "threshold":7}


def authored(ref, theme="historias"):
    return {"id":ref,"titulo":f"Construir {theme} que permitan comprobar el objetivo",
        "objetivo":f"Relacionar las {theme} con una necesidad verificable.",
        "estrategia":f"Construir un caso breve y conectar las {theme} con los roles implicados.",
        "docente":"Pedir que muestre un caso donde el criterio cambie al variar el rol.",
        "entregable":"Ficha con dos criterios comprobables y una versión comentada.",
        "indicador":"Los dos criterios indican qué se comprueba y cuándo se cumple.",
        "material":"Una hoja con un ejemplo propio y espacio para anotar la pregunta del docente.",
        "pasos":[f"Elige un caso y anota quién usaría las {theme}.",
            "Escribe dos criterios que puedan observarse en el caso elegido.",
            "Cambia el rol y comprueba qué criterio sigue siendo aplicable."]}


def validate_bits(profile, *bits):
    return validate(profile,json.dumps({"recomendaciones":bits}))


def test_model_cannot_cross_student_evidence_or_use_unverified_claims():
    p=profile(5,"Historias de usuario")
    with pytest.raises(ValueError,match="ids"):
        validate_bits(p,authored("A6"))
    wrong=authored("A5")
    wrong["estrategia"]="La rúbrica exige cinco entrevistas antes del próximo viernes."
    with pytest.raises(ValueError,match="contenido concreto"):
        validate_bits(p,wrong)
    title=authored("A5")
    title["docente"]="Profesor de Metodologías Ágiles"
    with pytest.raises(ValueError,match="acción concreta"):
        validate_bits(p,title)
    sample=authored("A5")
    sample["material"]="Plantilla oficial de historia de usuario (PDF autorizado)."
    with pytest.raises(study.InterventionReview) as error:
        validate_bits(p,sample)
    assert error.value.fields=={"A5":["material"]}


def test_repeated_strategy_with_different_activity_title_is_rejected():
    p=profile(5,"Historias de usuario")
    p["focus"].append(evidence("A8","Construcción de historias en equipos"))
    with pytest.raises(ValueError,match="repetidos"):
        validate_bits(p,authored("A5"),authored("A8"))


def test_different_evidence_yields_different_exercises_and_correct_day_count():
    plan = intent(Request(courseId=2, question="Genera un plan de estudio de cinco días para Ana Luna.")).options
    source={"source":"Moodle"}
    course={"name":"Curso de prueba","period":"Período de prueba"}
    p=profile(5,"Historias de usuario")
    a=document(course,p,plan,source,validate_bits(p,authored("A5")),"qwen3")
    b_profile=profile(6,"Práctica Scrum")
    b=document(course,b_profile,{**plan,"days":28},source,validate_bits(b_profile,authored("A6","Scrum")),"qwen3")
    assert len(a["text"]["schedule"])==5 and len(b["text"]["schedule"])==28
    assert "Historias de usuario" in a["text"]["schedule"][0]["activity"]
    assert "Práctica Scrum" in b["text"]["schedule"][0]["activity"]
    assert a["text"]["recommendations"][0]["exercise"] != b["text"]["recommendations"][0]["exercise"]
    assert all(day["evidence"]==["A5","S5"] for day in a["text"]["schedule"])
    assert b["text"]["schedule"][0]["session"]["instructions"]!=b["text"]["schedule"][7]["session"]["instructions"]
    assert a["modelApplied"] and a["generation"]=="qwen3"


@pytest.mark.parametrize("days", [7,14,21,28])
def test_all_week_lengths_preserve_dedication_and_include_a_deliverable(days):
    p=profile(5,"Historias de usuario")
    options={"kind":"plan","days":days,"minutes":25}
    doc=document({"name":"Curso","period":"Período"},p,options,{"source":"Moodle"},[authored("A5")],"qwen3")
    days_out=doc["text"]["schedule"]
    assert [d["day"] for d in days_out]==list(range(1,days+1))
    assert all(d["minutes"]==25 and d["session"]["product"] and d["check"] for d in days_out)


def test_generic_title_uses_explicit_moodle_topic_or_discloses_missing_detail():
    assert topic(evidence("A1","Examen 1","Actividad ficticia")) is None
    assert topic(evidence("A1","Examen 1","Tema: Mockups y accesibilidad. Consigna.")) == "Mockups y accesibilidad"
    plan=intent(Request(courseId=2,studentId=1,question="Genera un plan de estudio.")).options
    p=profile(1,"Examen 1")
    draft=document({"name":"Curso","period":"Período"},p,plan,{"source":"Moodle"},[],"qwen3")
    assert "Moodle no proporcionó consigna detallada, retroalimentación, rúbrica" in draft["text"]["limitation"]
    assert draft["text"]["topics"]==[]
    rec=draft["text"]["recommendations"][0]["intervention"]
    assert not draft["modelApplied"] and draft["generation"]=="coverage"
    assert rec["coverageOnly"] and "Solicita al docente" in rec["studentSteps"][1]


def test_generation_retries_invalid_content_and_never_substitutes_templates(monkeypatch):
    p=profile(5,"Historias de usuario")
    options=intent(Request(courseId=2,studentId=5,question="Genera un plan de estudio.")).options
    monkeypatch.setattr(main,"MODEL","qwen3:4b-instruct")
    monkeypatch.setattr(main.app.state,"http",object(),raising=False)
    prompts=[]

    async def generate(state, **kwargs):
        prompts.append(state["messages"][-1]["content"])
        return {"content":json.dumps({"recomendaciones":[authored("A6" if len(prompts)==1 else "A5")]})}

    monkeypatch.setattr(main,"model",generate)
    content,failure=asyncio.run(main.study_content(study,{"name":"Curso","period":"Período"},p,options,None))
    assert content[0]["id"]=="A5" and failure is None
    assert "Corrige" in prompts[1] and "ids de foco" in prompts[1]

    async def unavailable(*args, **kwargs):
        raise HTTPException(503,"Modelo desconectado")

    monkeypatch.setattr(main,"model",unavailable)
    content,failure=asyncio.run(main.study_content(study,{},p,options,None))
    assert content is None and "Vuelve a generar" in failure


def test_generation_repairs_only_the_teacher_actions_if_the_rest_is_valid(monkeypatch):
    p=profile(5,"Historias de usuario")
    options=intent(Request(courseId=2,studentId=5,question="Genera un plan de estudio.")).options
    monkeypatch.setattr(main,"MODEL","qwen3:4b-instruct")
    monkeypatch.setattr(main.app.state,"http",object(),raising=False)
    original=authored("A5")
    invalid={**original,"docente":"Profesor de Metodologías Ágiles"}
    calls=[]
    async def generate(state, **kwargs):
        calls.append(kwargs["schema"])
        if len(calls)==1:return {"content":json.dumps({"recomendaciones":[invalid]})}
        return {"content":json.dumps({"correcciones":{"A5":{"docente":original["docente"]}}})}
    monkeypatch.setattr(main,"model",generate)
    content,failure=asyncio.run(main.study_content(study,{"name":"Curso"},p,options,None))
    assert failure is None and content==[original]
    assert calls[0]==study.SCHEMA
    assert calls[1]["properties"]["correcciones"]["properties"]["A5"]["required"]==["docente"]
