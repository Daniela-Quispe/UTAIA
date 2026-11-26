import asyncio

import httpx

from app.main import Request
from app.notifications import intent, respond


def test_notification_questions_are_read_only_and_filter_by_intent():
    questions = {
        "¿Qué planes de estudio están pendientes de aprobación?": ("pending", None),
        "¿Qué recomendaciones se han enviado a Ana Luna?": ("sent", "Ana Luna"),
        "¿Qué estudiantes tienen planes aprobados sin enviar?": ("approved", None),
        "¿Qué correos presentaron errores?": ("failed", None),
        "Muéstrame el historial de notificaciones del curso.": ("history", None),
        "Envía por correo el plan aprobado.": ("manual", None),
        "Prepara un plan de estudio personalizado para Ana Luna.": None,
    }
    for question, expected in questions.items():
        assert intent(Request(courseId=6, question=question)) == expected


def test_notification_lookup_filters_and_does_not_reveal_address():
    def handle(request):
        assert request.method=="GET" and request.url.path=="/api/cursos/6/notificaciones/resumen"
        assert request.url.params["student"]=="10"
        return httpx.Response(200,json={"course":"Pruebas","total":1,"items":[{
            "id":"fixture","student":"Ana","version":1,"state":"Enviado","delivery":"Aceptado SMTP",
            "attempts":1,"date":"2026-11-25T19:00:00","email":"privado@example.test"}]})
    async def run():
        req=Request(courseId=6,studentId=10,question="¿Qué planes se han enviado?")
        async with httpx.AsyncClient(transport=httpx.MockTransport(handle)) as client:
            return await respond(req,"Bearer ejemplo",client,"http://127.0.0.1:5189","qwen3",intent(req),None)
    result=asyncio.run(run())
    assert result["tools"][0]["name"]=="consultar_notificaciones"
    assert "lectura" in result["answer"] and result["tables"][0]["rows"][0]["Envío"]=="Aceptado SMTP"
    assert "privado@example.test" not in str(result)
