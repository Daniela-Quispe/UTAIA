from types import SimpleNamespace

import pytest

from app.main import Arguments, Draft, ReadTool, Referenced, Request, TOOLS, project, route, validated


def test_course_context_is_fixed():
    req = Request(courseId=12, studentId=42, question="¿Cómo va este estudiante?")
    url, _, student = route(TOOLS["obtener_seguimiento_estudiante"], req, Arguments())
    assert url == "/api/cursos/12/estudiantes/42/seguimiento"
    assert student == 42
    with pytest.raises(ValueError):
        route(TOOLS["obtener_seguimiento_estudiante"], req, Arguments(student_id=999))
    with pytest.raises(ValueError):
        Arguments.model_validate({"student_id": 42, "courseId": 999})


def test_evidence_projection_and_charts_use_backend_values():
    facts, _, charts = project("metrics", {
        "students": 7, "average": 0, "progress": None,
        "trend": [{"activity": "Prueba", "value": 0}], "hiddenSecret": "secreto"
    })
    assert ("Promedio UTAIA / 10", 0) in facts
    assert not any("Finalización" in field for field, _ in facts)
    assert all(value != "secreto" for _, value in facts)
    assert charts[0]["series"][0]["value"] == 0


def test_unknown_evidence_and_narrative_numbers_are_rejected():
    fact = {"id": "E1", "label": "Promedio", "value": 7.2}
    data = {"facts": {"E1": fact}, "request": SimpleNamespace(courseId=1, studentId=None),
            "traces": [], "sources": [], "charts": [], "tables": []}
    draft = Draft(answer="El promedio fue 999", facts=["E50"], inferences=[
        Referenced(text="Conclusión sin evidencia", ids=["E50"]),
        Referenced(text="Promedio calculado en el sistema", ids=["E1"])
    ])
    result = validated(draft, data)
    assert result["facts"] == [fact]
    assert "999" not in result["answer"]
    assert result["inferences"] == [{"text": "Promedio calculado en el sistema", "evidence": ["E1"]}]


def test_empty_evidence_explicitly_marks_uncertainty():
    draft = Draft(answer="La actividad no se encuentra en los datos disponibles")
    report = validated(draft, {"facts": {}, "request": SimpleNamespace(courseId=1, studentId=None),
                              "traces": [], "sources": [], "charts": [], "tables": []})
    assert not report["facts"]
    assert report["uncertainty"]
    assert not report["recommendations"]
