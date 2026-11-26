"""Read-only reporting of delivery states. SMTP is only reachable through the teacher workflow."""
import re
import time

import httpx
from fastapi import HTTPException

from .academic import fold


def intent(req):
    q=fold(req.question)
    if re.search(r"\b(?:genera|prepara|crea|elabora|disena)\w*.*\bplan\b",q):
        return None
    if re.search(r"^\W*(?:envia|manda|remite|reenvia|aprueba|rechaza|autoriza)\b",q) and re.search(
            r"\b(?:correo|correos|aviso|notificacion|plan|planes)\b",q):
        return "manual",None
    previous=any(r.academic and r.academic.courseId==req.courseId and r.academic.intent=="notifications" for r in req.history[-2:])
    signal=re.search(r"\b(?:notificaciones?|correos?|envios?|plan(?:es)?|recomendaciones)\b",q)
    state=re.search(r"\b(?:pendient\w*|aprob\w*|rechaz\w*|enviad\w*|envio|error\w*|fall\w*|historial)\b",q)
    if not (signal and state or previous and state and re.match(r"^\W*(?:y\b|tambien\b|ahora\b)",q)):
        return None
    kind=("failed" if re.search(r"\b(?:error\w*|fall\w*)\b",q) else
          "approved" if re.search(r"\baprobados?\b.*\bsin (?:enviar|envio)\b",q) else
          "pending" if re.search(r"\bpendient\w*\b.*\b(?:aproba\w*|revision)\b",q) else
          "sent" if re.search(r"\b(?:enviad\w*|han enviado)\b",q) else "history")
    found=re.search(r"\b(?:enviado a|enviadas a|para|de)\s+([\wÀ-ÿ-]+(?:\s+[\wÀ-ÿ-]+){1,5}?)(?=\s+(?:del curso|en el curso)\b|[?.!,;]|$)",
                    req.question,re.IGNORECASE)
    person=found[1] if found and not re.match(
        r"(?:el|la|los|las|este|ese|esta|esa|todo|estudio|notificaciones?|planes?|envios?|correos?|curso)\b",fold(found[1])) else None
    return kind,person


async def respond(req,authorization,client,backend,model,choice,emit):
    kind,person=choice
    stamp=time.monotonic()
    evidence,rows=[],[]
    total=0
    if kind=="manual":
        answer="Puedes aprobar o enviar un plan desde Notificaciones con tu cuenta docente. Abre la versión y confirma el destinatario y la modalidad."
        tools=[]
    else:
        if emit:
            await emit("phase","Consultando el historial registrado de notificaciones.")
        params={"kind":kind}
        if person: params["person"]=person
        if req.studentId: params["student"]=req.studentId
        reply=await client.get(f"{backend}/api/cursos/{req.courseId}/notificaciones/resumen",
            headers={"Authorization":authorization},params=params,timeout=12)
        if reply.status_code in (401,403,404):
            raise HTTPException(reply.status_code,"El curso o estudiante no está disponible en tu ámbito.")
        reply.raise_for_status()
        result=reply.json()
        total=result["total"]
        group={"pending":"planes pendientes de revisión","sent":"planes con envío registrado",
               "approved":"planes aprobados pendientes de envío","failed":"envíos fallidos","history":"registros de planes"}[kind]
        answer=(f"Encontré {total} {group}" if total else f"No encontré {group}")+(
            f" para {person}." if person else f" en {result['course']}.")
        if kind=="sent" and total:
            answer+=" La aceptación SMTP y el registro simulado no acreditan la recepción ni la lectura del mensaje."
        for row in result["items"]:
            rows.append({"Estudiante":row["student"],"Versión":row["version"],"Plan":row["state"],
                         "Envío":row["delivery"],"Intentos":row["attempts"],"Fecha":row["date"][:10]})
            evidence.append({"id":"P"+row["id"],"label":row["student"]+" · versión "+str(row["version"]),
                "value":row["state"]+" · "+row["delivery"],"source":"Registro de UTAIA","updated":row["date"]})
        tools=[{"name":"consultar_notificaciones","ok":True,"durationMs":round((time.monotonic()-stamp)*1000),"evidenceCount":len(evidence)}]
    if emit:
        await emit("delta",answer)
    return {"answer":answer,"facts":evidence[:5],"evidence":evidence,"inferences":[],"recommendations":[],
            "tables":[{"title":"Historial de notificaciones","rows":rows}] if rows else [],"charts":[],"tools":tools,
            "sources":[{"source":"Registro de UTAIA","partial":False}] if tools else [],"model":model,
            "uncertainty":"Se muestran los 20 registros más recientes. Puedes consultar el resto en Notificaciones." if total>20 else None,
            "courseId":req.courseId,"studentId":req.studentId,
            "academic":{"courseId":req.courseId,"studentIds":[req.studentId] if req.studentId else [],
                        "intent":"notifications","scope":"individual" if req.studentId else "course"}}
