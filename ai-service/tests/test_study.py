from app.main import AcademicContext, Recent, Request
from app.study import document, intent, selection, topic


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


def evidence(ref, activity, description=None):
    return {"id":ref,"activity":activity,"observation":"Calificación registrada","status":"Calificada",
            "component":"APE","part":1,"grade":2,"max":10,"normalized":2,"date":None,"url":None,"description":description}


def profile(identifier, activity):
    anchor = evidence(f"A{identifier}", activity)
    return {"id":identifier,"name":f"Estudiante {identifier}","focus":[anchor],"strengths":[],"alerts":[],
            "reference":dict(anchor,id=f"S{identifier}"),"summary":{"progress":50}}


def test_model_cannot_choose_invented_activity_or_cross_student_evidence():
    profiles=[profile(5,"Historias de usuario"),profile(6,"Práctica Scrum")]
    selected=selection(profiles,[{"student":5,"evidence":"A6","method":"worked"},
                                 {"student":6,"evidence":"A6","method":"una acción inventada"},
                                 {"student":6,"evidence":"A6","method":"practice"}])
    assert selected=={6:("A6","practice")}


def test_different_evidence_yields_different_exercises_and_correct_day_count():
    plan = intent(Request(courseId=2, question="Genera un plan de estudio de cinco días para Ana Luna.")).options
    source={"source":"Moodle"}
    a=document(profile(5,"Historias de usuario"),plan,source,("A5","worked"))
    b=document(profile(6,"Práctica Scrum"),plan,source,("A6","practice"))
    assert len(a["text"]["schedule"])==len(b["text"]["schedule"])==5
    assert "Historias de usuario" in a["text"]["schedule"][0]["activity"]
    assert "Práctica Scrum" in b["text"]["schedule"][0]["activity"]
    assert a["text"]["recommendations"][0]["exercise"] != b["text"]["recommendations"][0]["exercise"]
    assert all(day["evidence"]==["A5"] for day in a["text"]["schedule"])


def test_generic_title_uses_explicit_moodle_topic_or_discloses_missing_detail():
    assert topic(evidence("A1","Examen 1","Actividad ficticia")) is None
    assert topic(evidence("A1","Examen 1","Tema: Mockups y accesibilidad. Consigna.")) == "Mockups y accesibilidad"
    plan=intent(Request(courseId=2,studentId=1,question="Genera un plan de estudio.")).options
    draft=document(profile(1,"Examen 1"),plan,{"source":"Moodle"},None)
    assert "Moodle no detalla el tema" in draft["text"]["limitation"]
    assert draft["text"]["topics"]==[]
