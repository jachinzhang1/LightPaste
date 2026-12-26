namespace LightPaste
{
    internal sealed class Peer
    {
        public string IP, Name, Id;
        public bool Online, Manual, Mesh;
        public Peer(string ip, string name, string id = null)
        {
            IP = ip;
            Name = name;
            Id = id;
        }
    }
}
