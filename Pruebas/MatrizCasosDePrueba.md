# Matriz de casos de prueba — Aerolínea VIP (Segunda Entrega, Segundo Parcial)

Casos del enunciado, sección 13.7. Los **18 casos Críticos** deben quedar en verde para que la entrega sea válida.
La columna **Resultado** se llena **después de ejecutar** (🟢 aprobado / 🔴 rechazado, con la causa). Los errores que aparezcan
se documentan; no se corrigen en esta entrega.

- **XUnit** = prueba automática en la carpeta `Pruebas/` (se corre en *Prueba → Explorador de pruebas*).
- **Manual** = se ejecuta en el navegador con la aplicación levantada y se guarda captura de pantalla como evidencia.
- Filtrar en Test Explorer por caso: escribir `Trait:"CP-012"` en el cuadro de búsqueda.

Datos de prueba: aeronaves AV-01/02/03 (Embraer Phenom 300E, 7 asientos), ruta Guayaquil (mar/jue/sáb), ruta Manta (lun/mié/vie),
Galápagos (4 tramos dominicales), pasajeros ficticios. Contraseña de los usuarios de demostración: `Aerolinea2026`.

| ID | Req. | Escenario | Prioridad | Tipo | Prueba XUnit (método) / pasos manuales | Resultado | Evidencia / causa |
|---|---|---|---|---|---|---|---|
| CP-001 | RF-001 | Registro válido | Crítica | Manual | `/Identity/Account/Register`: correo nuevo + contraseña válida → cuenta creada con rol Pasajero | ⚪ | |
| CP-002 | RF-002 | Inicio de sesión válido | Crítica | Manual | Login con `pasajero1@aerolineavip.com` / `Aerolinea2026` → entra al área autorizada | ⚪ | |
| CP-003 | RF-002, RF-005 | Credenciales incorrectas | Crítica | Manual | Login con contraseña errónea → mensaje genérico, sin revelar si el correo existe | ⚪ | |
| CP-004 | RF-005 | Acceso administrativo indebido | Crítica | XUnit + Manual | `ReglasNegocioPruebas.PU07_AccionFueraDelRol_EsDenegada`; manual: con `pasajero1` abrir `/Admin` → acceso denegado | ⚪ | |
| CP-005 | RF-009 | Búsqueda por origen, destino y fecha | Alta | Manual | Inicio → buscar UIO/GYE en un martes → lista de vuelos con datos de MongoDB | ⚪ | |
| CP-006 | RF-011 | Día de operación no válido | Crítica | XUnit | `PU02_RutaGuayaquil_SoloOperaMartesJuevesYSabado`, `PU02_FrecuenciaInactiva_NoCuentaComoDiaDeOperacion`, `DiaSemana_EmpiezaEnLunesYTerminaEnDomingo` | ⚪ | |
| CP-007 | RF-010, RF-012 | Verificación de horarios | Alta | Manual | Abrir un vuelo → hora de salida/llegada y origen/destino correctos | ⚪ | |
| CP-008 | RF-013, RF-052 | Viaje a Galápagos con escala | Crítica | XUnit + Manual | `CP008_GalapagosConEscala_CuatroTramosContinuosSonAceptados`; manual: Administración → Itinerarios → Tramos del itinerario de Galápagos (4 tramos en orden) | ⚪ | |
| CP-009 | RF-017 | Límite de siete asientos | Crítica | XUnit | `PU01_HayCupo_RechazaOcuparMasDeLaCapacidad` (7, 8, último asiento, vuelo lleno) | ⚪ | |
| CP-010 | RF-018, RF-019 | Asignación de aeronave | Crítica | XUnit + Manual | `CP010_AeronaveConHorarioSolapado_SeRechaza`; manual: Vuelos → Editar → asignar una aeronave que ya vuela a esa hora → error | ⚪ | |
| CP-011 | RF-020, RF-047 | Aeronave no disponible | Crítica | XUnit + Manual | `CP011_AeronaveNoDisponible_NoSeAsigna`; manual: poner una aeronave en MANTENIMIENTO e intentar asignarla | ⚪ | |
| CP-012 | RF-021, RF-022 | Asiento ya ocupado | Crítica | XUnit + Manual | `CP012_AsientoYaOcupado_SeRechazaLaSegundaAsignacion`; manual: elegir un asiento rojo/morado → no se permite | ⚪ | |
| CP-013 | RF-050 | Solicitudes concurrentes | Crítica | Manual | Dos navegadores (dos pasajeros) eligen el mismo único asiento libre y confirman casi a la vez → solo uno obtiene la reserva; el otro vuelve al mapa con el aviso "ya no está disponible" | ⚪ | |
| CP-014 | RF-024 | Datos obligatorios del pasajero | Alta | XUnit + Manual | `PU08_PasajeroSinCamposObligatorios_SeInformaElError`; manual: dejar nombres vacíos en el formulario de pasajeros | ⚪ | |
| CP-015 | RF-025, RF-026 | Creación de reserva | Crítica | Manual | Buscar → asientos → pasajeros → confirmar → reserva `RV…` en estado PENDIENTE (24 h) | ⚪ | |
| CP-016 | RF-027 | Consulta de reservas propias | Alta | Manual | `pasajero1` → Mis reservas: solo aparecen las suyas | ⚪ | |
| CP-017 | RF-029, RF-030 | Compra con pago aprobado | Crítica | XUnit + Manual | `CP017_PagoAprobado_LaCompraQuedaPagada`; manual: pagar con tarjeta `4242 4242 4242 4242` → reserva CONFIRMADA | ⚪ | |
| CP-018 | RF-030 | Pago rechazado | Crítica | XUnit + Manual | `PU06_PagoRechazado_NoSePresentaComoPagado`, `PagoSimulado_RechazaTarjetasQueTerminanEnCeros`; manual: tarjeta terminada en `0000` → rechazado, la reserva sigue PENDIENTE | ⚪ | |
| CP-019 | RF-032 | Cancelación | Alta | XUnit + Manual | `CP019_PorcentajeDeReembolso_SegunLaAnticipacion`; manual: cancelar una reserva y ver el asiento liberado | ⚪ | |
| CP-020 | RF-035, RF-036 | Check-in válido | Alta | XUnit + Manual | `CheckIn_VentanaDeTiempo`, `CheckIn_MensajesSegunElMotivo`; manual: reserva CONFIRMADA dentro de la ventana → pase de abordar | ⚪ | |
| CP-021 | RF-035, RF-036 | Check-in no autorizado | Crítica | XUnit + Manual | `CP021_CheckInYComprobantes_SoloDelDuenioOCounter`; manual: con `pasajero2` abrir el check-in de una reserva de `pasajero1` → denegado | ⚪ | |
| CP-022 | RF-031, RF-033 | Consulta de comprobante | Alta | Manual | Compra confirmada → Comprobantes → CNF/ACAD con su estado | ⚪ | |
| CP-023 | RF-038, RF-039 | Asistencia desde counter | Alta | Manual | `counter@aerolineavip.com` → buscar reserva por código → check-in/gestionar; revisar que quede en `auditoria` | ⚪ | |
| CP-024 | RF-043, RF-044 | Gestión administrativa | Alta | Manual | Administrador → editar aeropuerto/aeronave/vuelo; respeta las restricciones | ⚪ | |
| CP-025 | RF-045, RF-046 | Reporte de ocupación | Media | Manual | Administración → Reportes → Ocupación por fecha y ruta; comparar con los datos | ⚪ | |
| CP-026 | RF-048 | Integridad referencial | Crítica | Manual | Abrir `/Reservas/SeleccionAsiento/000000000000000000000000` o un vuelo inexistente → se rechaza ("vuelo no disponible"); tampoco se elimina una ruta/aeropuerto en uso | ⚪ | |
| CP-027 | RF-051 | Validación en servidor | Crítica | XUnit + Manual | `CP027_NombreConNumeros_ElServidorLoRechaza`, `DocumentoConFormatoInvalido_SeRechaza`, `Tarjeta_ConUnDatoInvalido_SeRechazaEseCampo`; manual: desactivar JavaScript y enviar datos inválidos | ⚪ | |
| CP-028 | RF-034 | Solicitud repetida | Crítica | XUnit + Manual | `CP028_LaClaveDeIdempotencia_EsLaMismaEnUnDobleClic`; manual: doble clic en "Confirmar" y "Pagar" → una sola reserva / un solo cobro | ⚪ | |
| CP-029 | RNF-009 | Diseño adaptable | Alta | Manual | Inicio, búsqueda, reserva y check-in en escritorio, tablet y móvil (DevTools del navegador) | ⚪ | |
| CP-030 | RNF-017 | Accesibilidad básica | Media | Manual | Navegar con Tab/Enter; etiquetas y mensajes comprensibles | ⚪ | |
| CP-031 | RNF-013 | Restauración de respaldo | Crítica | Manual | `mongodump` de `AerolineaVIP_MongoBD` → `mongorestore` en una base de prueba → comparar conteos de colecciones | ⚪ | |
| CP-032 | RF-049 | Trazabilidad | Alta | XUnit + Manual | `Auditoria_SiMongoFalla_NoLanzaExcepcionYRegistraUnAviso`; manual: cancelar una reserva y revisar en MongoDB la colección `auditoria` (usuarioId, fecha, operacion, resultado) | ⚪ | |

## Otras pruebas automáticas (apoyo)

`BorradorReserva_*` (la reserva temporal vive en la sesión sin serializar), validaciones de pasajero y tarjeta, estados de reserva (`PU05_TransicionesDeReserva`),
IVA, límite de siete pasajeros y mensajes de cupo.

## Pruebas de concurrencia e integridad (13.6)

| Escenario | Cómo se cubre |
|---|---|
| Último asiento / asiento duplicado | Doble barrera en `ServicioReservas.CrearReservaAsync`: revisa antes de insertar y, si dos insertan a la vez, gana la asignación con el `_id` menor. Manual CP-013. |
| Reserva cancelada | `CancelarAsync` libera las asignaciones; la disponibilidad se recalcula en cada consulta. |
| Reserva pendiente | Bloqueo temporal de 24 h con expiración automática (`ExpiradorReservas`). |
| Conflicto de aeronave | `ServicioProgramacion.EditarVueloAsync` + `ReglasNegocio.Traslapan`. |
| Reintento de pago | Una compra por reserva; el pago aprobado solo se aplica si la compra sigue PENDIENTE (no duplica el cobro). |
| Fallo al confirmar | Compensación: si algo falla se borran las asignaciones y la reserva creadas. |
