from app.academic import Product, plan
from app.main import AcademicContext, Recent, Request


def context(*ids, part=1):
    return Recent(question="Consulta anterior", answer="Texto libre sin autoridad.",
                  academic=AcademicContext(courseId=10, studentIds=list(ids), part=part,
                                           intent="rank", scope="course"))


def request(question, prior=None):
    return Request(courseId=10, question=question, history=[prior] if prior else [])


def test_ranking_and_followup_preserve_first_partial_and_cohort():
    query = plan(request("¿Qué estudiantes tienen el promedio más bajo del primer parcial?"))
    assert query.kind == "rank" and query.part == 1 and not query.high
    detail = plan(request("Muéstrame sus calificaciones por ACD, APE y AA.", context(4,9,11)))
    assert (detail.kind, detail.ids, detail.part, detail.component) == ("grades", (4,9,11), 1, None)
    assert detail.filters() == {"view": "profile", "part": 1, "students": "4,9,11"}


def test_individual_ellipsis_and_comparison_reset():
    individual = plan(request("¿Cómo se calcula la nota de Rosa Navas del primer parcial?"))
    assert (individual.kind, individual.person, individual.part) == ("calculation","Rosa Navas",1)
    implicit = plan(request("¿En qué componente presenta mayores dificultades?", context(8)))
    assert (implicit.kind, implicit.ids, implicit.part) == ("weakness",(8,),1)
    compare = plan(request("Compara su rendimiento entre ambos parciales.",context(8)))
    assert (compare.kind, compare.ids, compare.part) == ("compare_parts",(8,),None)
    group = plan(request("¿Qué estudiantes necesitan mayor seguimiento y por qué?",context(8)))
    assert group.kind == "support" and group.ids == ()


def test_scope_and_state_are_explicit_in_individual_evidence():
    req=request("Muéstrame sus calificaciones.",context(7))
    intent=plan(req)
    data={"profiles":[{"id":7,"name":"Rosa Navas","score":{"parts":[{"number":1,"max":10,"score":None,
            "subtotal":0,"components":[{"code":"ACD","max":4,"score":None,"items":[
                {"name":"Examen 1","grade":0,"max":2,"points":0,"contribution":2,"finalPoints":0,"state":"Calificada"},
                {"name":"Examen 2","grade":None,"max":2,"points":None,"contribution":2,"state":"Pendiente de calificar"}
            ]}]}]}}],"group":{"first":9.99},"data":{"source":"Moodle"}}
    result=Product(data,intent,req,"modelo")
    result.individual()
    value=result.response([])
    rows=value["tables"][1]["rows"]
    assert rows[0]["Nota"] == 0 and rows[0]["Aporte a la nota final"] == 0
    assert rows[1]["Nota"] is None and rows[1]["Estado"] == "Pendiente de calificar"
    assert "9,99" not in value["answer"] and not value["charts"]
    assert value["studentId"] == 7


def test_recommendation_choices_are_confined_to_each_student():
    req=request("Genera recomendaciones para cada estudiante.")
    result=Product({},plan(req),req,"modelo")
    result.recommendations([
        {"id":1,"name":"Rosa","options":[{"id":"E1","focus":"Taller A","action":"entrega"}]},
        {"id":2,"name":"Sara","options":[{"id":"E2","focus":"Examen B","action":"retroalimentacion"}]},
    ],{1:"E2"})
    assert result.actions[0]["evidence"] == ["E1"]
    assert "Taller A" in result.actions[0]["text"] and "Examen B" in result.actions[1]["text"]


def test_support_remembers_the_ranked_cohort_and_partial():
    support=plan(request("¿Cuál de ellos necesita mayor seguimiento?",context(4,9,11)))
    assert (support.kind,support.ids,support.part)==("support",(4,9,11),1)
    comparison=plan(request("Compara su rendimiento con el segundo parcial.",context(9)))
    assert (comparison.kind,comparison.ids,comparison.part)==("compare_parts",(9,),None)


def test_group_progress_and_missing_final_keep_distinct_scopes():
    pending=plan(request("¿Qué estudiantes todavía no tienen nota final?",context(4,9)))
    assert pending.kind=="missing" and not pending.ids
    progress=plan(request("¿Qué estudiantes tienen actividades pendientes?",context(4,9)))
    assert progress.kind=="progress" and not progress.ids
    individual=plan(request("Muéstrame las notas de estudiante ID 9 del primer parcial."))
    assert (individual.ids,individual.person,individual.part)==((9,),None,1)
