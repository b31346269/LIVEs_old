using TMPro;
using UnityEngine;


public class UserStatus : MonoBehaviour
{
    [SerializeField]
    private TextMeshProUGUI User_ID;

    private void OnEnable()
    {
        User_ID.text = "User : " + GlobalVar.user_Name;
        GlobalVar.OnUserNameChanged += UpdateUserText;
    }

    private void OnDisable()
    {
        GlobalVar.OnUserNameChanged -= UpdateUserText;
    }

    private void UpdateUserText(string newUser)
    {
        User_ID.text = "User : " + newUser;
    }
}
