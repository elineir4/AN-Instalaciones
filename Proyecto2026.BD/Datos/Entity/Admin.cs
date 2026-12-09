using System;
using System.Collections.Generic;
using System.Text;

namespace Proyecto2026.BD.Datos.Entity;

public class Admin : EntityBase
{
    public required string NombreUsuario { get; set; }
    public required string PasswordHash { get; set; }
    public bool Activo { get; set; } = true;
}

