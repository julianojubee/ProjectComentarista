namespace ControleFutebolWeb.Models
{
    // Time que o usuário marcou com a estrela em /Infos: aparece sempre na frente,
    // qualquer que seja o filtro.
    public class TimeFavoritoUsuario
    {
        public int Id { get; set; }

        public int TimeId { get; set; }
        public Time Time { get; set; } = null!;

        public string UsuarioId { get; set; } = "";
        public ApplicationUser Usuario { get; set; } = null!;
    }
}
